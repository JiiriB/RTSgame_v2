using System;
using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Odpuzování jednotek (separation): překrývající se jednotky se od sebe
    /// odsunou. Jednoduchá náhrada fyziky – jednotky se „prodírají“ davem,
    /// ale nestojí jedna v druhé. Kdo komu uhne, závisí na tom, jestli jednotky
    /// stojí, nebo jdou, a jestli jsou spojenci (úkol 3.4).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Princip:</b> dvě jednotky se překrývají, když je vzdálenost středů
    /// menší než součet poloměrů. Překryv = (r₁ + r₂) − vzdálenost. Posuny od
    /// všech sousedů se sečtou a omezí na nejvyšší délku za krok.
    /// </para>
    /// <para>
    /// <b>Kdo uhýbá</b> („stojí“ = nemá rozkaz k pohybu; i jednotka vracející se
    /// na stanoviště stojí):
    /// <code>
    /// dvojice                          stojící            jdoucí
    /// spojenci: stojí + jde            uhne (½, stranou)  nic – projde
    /// nepřátelé: stojí + jde           nic – blokuje      odsune se (½)
    /// stejný stav (oba stojí/oba jdou) symetricky ¼ obě
    /// </code>
    /// Symetrické odpuzování: každá z dvojice se posune o 1/<see cref="MovementTuning.SeparationDivisor"/>
    /// překryvu. Jednostranné: uhýbající se posune o 1/<see cref="MovementTuning.OneSidedSeparationDivisor"/>
    /// – tedy o tolik, o kolik by se dvojice rozestoupila symetricky.
    /// Stojící nepřítel se tak jdoucí jednotkou nedá odtlačit (blokování tělem,
    /// CLAUDE.md, sekce Pohyb); tvrdou hranici navíc hlídá <see cref="UnitBlocking"/>.
    /// Dva jdoucí spojenci s různou předností (<see cref="MovePriority"/>, pravidlo B):
    /// odsune se jen ten s menší předností.
    /// </para>
    /// <para>
    /// Od úkolu 3.5 je odpuzování jen „záchranná síť“: krok jednotky se ořezává
    /// o všechny jednotky a spojenci uhýbají na žádost (<see cref="YieldPass"/>)
    /// dřív, než by k překryvu došlo. Překryv tak vzniká jen výjimečně (návrat
    /// na stanoviště, jednotky vytvořené na sobě) a odpuzování ho během pár
    /// kroků vyřeší.
    /// </para>
    /// <para>
    /// <b>Uhnutí stranou:</b> stojící spojenec neuhýbá jen přímo od procházejícího
    /// (to by ho dav tlačil před sebou celou chodbou), ale šikmo do strany od
    /// směru chůze: směr = „od procházejícího“ + kolmice ke směru chůze na tu
    /// stranu, na které uhýbající stojí. Když stojí přesně v ose, stranu určí
    /// dvojice ID. U zdi kolmou složku zastaví terén a zbude posun dopředu.
    /// </para>
    /// <para>
    /// <b>Stanoviště:</b> kdo uhýbá jdoucímu spojenci – nebo spojenci, který
    /// už sám uhnul (uhýbání se šíří davem) – a stanoviště ještě nemá, zapamatuje
    /// si pozici před uhnutím a později se tam vrátí (<see cref="HomeReturn"/>).
    /// Obyčejné „usazování“ stojícího davu (např. po příchodu) stanoviště nevytváří.
    /// </para>
    /// <para>
    /// <b>Dvě fáze („Jacobiho“ styl):</b> nejdřív se VŠEM jednotkám spočítá posun
    /// z pozic zachycených na začátku fáze, teprve potom se posuny provedou.
    /// Alternativa „posouvat hned“ (Gauss–Seidel) by byla také deterministická,
    /// ale výsledek by závisel na pořadí ID – jednotka s nižším ID by vždy
    /// „uhnula první“. Takhle dostane každá symetrická dvojice přesně opačné
    /// posuny a odpuzování nezávisí na pořadí zpracování. (Sčítání Fix je
    /// celočíselné, tedy přesně asociativní – na rozdíl od float.)
    /// </para>
    /// <para>
    /// Kolizní vrstvy (CLAUDE.md, sekce 4): letci se odpuzují jen od letců,
    /// pozemní a vodní jednotky jen od sebe navzájem.
    /// </para>
    /// </remarks>
    internal static class Separation
    {
        /// <summary>
        /// Spočítá a provede odstrčení všech jednotek. Pozice v
        /// <see cref="NavigationRuntime.Positions"/> a mřížka musí být aktuální.
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu (mřížka, pomocná pole).</param>
        /// <param name="maxRadius">Největší poloměr kolize mezi jednotkami (určuje dosah dotazu do mřížky).</param>
        public static void Apply(World world, NavigationRuntime navigation, Fix maxRadius)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            FixVec2[] pushes = navigation.Pushes;
            bool[] moving = navigation.Moving;
            bool[] yielding = navigation.Yielding;

            // 0) Snímek stavu „jde / stojí“ – během fáze se nemění.
            for (int i = 0; i < entities.Count; i++)
            {
                moving[i] = entities[i].HasMoveTarget;
            }

            // 1) Výpočet posunů – jen čte snímek, nic nemění.
            bool[] arriving = navigation.PushedByArriving;
            for (int i = 0; i < entities.Count; i++)
            {
                pushes[i] = ComputePush(world, navigation, i, maxRadius, out yielding[i], out arriving[i]);
            }

            // 2) Provedení – v pořadí EntityId; posun se přijme, jen když „energie
            // překryvu“ jednotky se sousedy (na jejich AKTUÁLNÍ pozici) klesne
            // (úkol 3.5, viz AcceptIfLessOverlap). DETERMINISMUS: pořadí je pevné;
            // kontrola čte už posunuté dřívější jednotky, takže výsledek na pořadí
            // závisí – ale na všech počítačích stejně.
            Fix blockingReach = maxRadius + maxRadius + MovementTuning.MaxOneSidedSeparationPerTick;
            for (int i = 0; i < entities.Count; i++)
            {
                if (pushes[i] == FixVec2.Zero)
                {
                    continue;
                }

                Entity entity = entities[i];
                FixVec2 from = entity.Position;
                FixVec2 to = TerrainCollision.Move(
                    world.Map,
                    world.Obstacles.Tiles,
                    entity.MovementIndex,
                    navigation.IsAirLayer(entity.MovementIndex),
                    from,
                    from + pushes[i]);
                to = AcceptIfLessOverlap(world, navigation, i, from, to, blockingReach);

                if (!moving[i] && yielding[i] && to != from)
                {
                    // Pravidlo 4.8: odsunul ji přicházející spojenec → nevrací se
                    // (nové stanoviště = aktuální pozice); procházející → zapamatuje
                    // si, kde stála (jen při prvním uhnutí).
                    if (arriving[i])
                    {
                        entity.ClearHome();
                    }
                    else if (!entity.HasHome)
                    {
                        entity.SetHome(from, MovementTuning.ReturnTimeoutTicks);
                    }
                }

                entity.Position = to;
            }
        }

        /// <summary>
        /// Součet odstrčení jednotky <paramref name="index"/> od všech překrývajících se sousedů.
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu (snímek pozic a stavu „jde“).</param>
        /// <param name="index">Index jednotky.</param>
        /// <param name="maxRadius">Největší poloměr kolize (dosah dotazu do mřížky).</param>
        /// <param name="yieldsToAlly">True, když jednotka (stojící) uhýbá jdoucímu nebo už uhnutému spojenci.</param>
        /// <param name="pushedByArriving">True, když (stojící) jednotka uhýbá jdoucímu spojenci, který PŘICHÁZÍ (pravidlo 4.8).</param>
        private static FixVec2 ComputePush(World world, NavigationRuntime navigation, int index, Fix maxRadius, out bool yieldsToAlly, out bool pushedByArriving)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            FixVec2[] positions = navigation.Positions;
            bool[] moving = navigation.Moving;
            SpatialGrid grid = navigation.Grid;
            yieldsToAlly = false;
            pushedByArriving = false;

            Entity self = entities[index];
            if (self.CollisionRadius == Fix.Zero)
            {
                return FixVec2.Zero;
            }

            bool selfAir = navigation.IsAirLayer(self.MovementIndex);
            bool selfMoving = moving[index];
            FixVec2 position = positions[index];
            FixVec2 push = FixVec2.Zero;
            bool oneSided = false;

            grid.GetCellRange(position, self.CollisionRadius + maxRadius, out int minX, out int minY, out int maxX, out int maxY);
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    foreach (int other in grid.GetCell(cx, cy))
                    {
                        if (other == index)
                        {
                            continue;
                        }

                        Entity neighbour = entities[other];
                        if (navigation.IsAirLayer(neighbour.MovementIndex) != selfAir)
                        {
                            continue;
                        }

                        Fix minDistance = self.CollisionRadius + neighbour.CollisionRadius;
                        FixVec2 delta = position - positions[other];
                        long distanceSquaredRaw = RawLengthSquared(delta);
                        if (distanceSquaredRaw >= minDistance.Raw * minDistance.Raw)
                        {
                            continue;
                        }

                        bool allies = world.AreAllies(self.OwnerId, neighbour.OwnerId);
                        bool neighbourMoving = moving[other];
                        Fix overlap = minDistance - delta.Length();
                        FixVec2 away = distanceSquaredRaw == 0
                            ? CoincidentDirection(self.Id, neighbour.Id)
                            : delta.Normalized();

                        if (selfMoving && neighbourMoving && allies
                            && MovePriority.EffectiveOrder(self) != MovePriority.EffectiveOrder(neighbour))
                        {
                            // Pravidlo B: odsune se jen jednotka s menší předností.
                            if (MovePriority.EffectiveOrder(neighbour) < MovePriority.EffectiveOrder(self))
                            {
                                push += away * (overlap / MovementTuning.OneSidedSeparationDivisor);
                                oneSided = true;
                            }
                        }
                        else if (selfMoving == neighbourMoving)
                        {
                            // Stejný stav: symetricky. Stojící spojenec, který už uhnul
                            // (má stanoviště), ale „předá“ uhýbání dál – i soused uhne.
                            push += away * (overlap / MovementTuning.SeparationDivisor);
                            if (!selfMoving && allies && neighbour.HasHome)
                            {
                                yieldsToAlly = true;
                            }
                        }
                        else if (!selfMoving && allies)
                        {
                            // Stojící spojenec uhýbá jdoucímu – stranou od jeho směru.
                            FixVec2 heading = positions[other] - navigation.StepStartPositions[other];
                            push += SidestepDirection(away, delta, heading, self.Id, neighbour.Id) * (overlap / MovementTuning.OneSidedSeparationDivisor);
                            oneSided = true;
                            yieldsToAlly = true;
                            pushedByArriving |= YieldPass.IsArriving(world, neighbour, self.HasHome ? self.Home : position);
                        }
                        else if (selfMoving && !allies)
                        {
                            // Jdoucí jednotka narazila do stojícího nepřítele – odsune se jen ona.
                            push += away * (overlap / MovementTuning.OneSidedSeparationDivisor);
                            oneSided = true;
                        }

                        // Zbývající případy: jdoucí jednotka a stojící spojenec (projde,
                        // uhne spojenec), stojící jednotka a jdoucí nepřítel (blokuje,
                        // nehne se) – posun 0.
                    }
                }
            }

            // Omezení délky posunu – směr zůstane, zkrátí se jen délka.
            Fix max = oneSided ? MovementTuning.MaxOneSidedSeparationPerTick : MovementTuning.MaxSeparationPerTick;
            if (RawLengthSquared(push) > max.Raw * max.Raw)
            {
                push = push.Normalized() * max;
            }

            return push;
        }

        /// <summary>
        /// Přijme posun z odpuzování, jen když se tím zmenší „energie překryvu“
        /// jednotky se sousedy (součet DRUHÝCH MOCNIN zanoření, viz
        /// <see cref="OverlapEnergy"/>); jinak zkusí poloviční posun, jinak
        /// jednotka zůstane.
        /// </summary>
        /// <remarks>
        /// Proč ne tvrdý ořez „nikdy se k nikomu nepřibliž do překryvu“: v hustém
        /// shluku ho okolní jednotky, které stojí natěsno, zakáží v každém směru
        /// a malý překryv by trval věčně (zjištěno testem hustoty – 277 kroků).
        /// Proč ne posun bez kontroly: odsunutá jednotka by mohla vrazit do
        /// třetí a vytvořit nový, větší překryv (zjištěno testem čelního střetu).
        /// <para>
        /// <b>Proč druhé mocniny, ne prostý součet</b> (úkol 3.5, test hustoty):
        /// odpuzování je náhrada pružin mezi jednotkami a jeho přirozenou mírou
        /// je energie pružin ½·Σ zanoření². Posun z odpuzování (úměrný překryvu)
        /// je přesně její gradient, takže dost malý krok ji vždy sníží. Prostý
        /// součet zanoření (dříve) má v natěsno namačkaném davu „plochá“ místa:
        /// jednotka zaklíněná o 0,49 dlaždice v sousedovi by posunem velký
        /// překryv zmenšila, ale stejně velký malý překryv vytvořila u souseda,
        /// který se jí zatím jen dotýkal – součet se nezměnil, posun se odmítl
        /// a překryv zůstal NAVŽDY (23 dvojic po ustálení, až 0,49 dlaždice).
        /// Se čtverci se jeden hluboký překryv rozloží do několika mělkých
        /// (0,49² &gt; 0,41² + 0,08²), ty se šíří davem k jeho okraji a zmizí.
        /// Velký nový překryv s třetí jednotkou energii naopak zvýší, takže
        /// původní ochrana zůstává.
        /// </para>
        /// DETERMINISMUS: celočíselné vzdálenosti a čtverce v <c>long</c>,
        /// sousedé v pevném pořadí mřížky.
        /// </remarks>
        private static FixVec2 AcceptIfLessOverlap(World world, NavigationRuntime navigation, int index, FixVec2 from, FixVec2 to, Fix reach)
        {
            if (to == from)
            {
                return from;
            }

            long before = OverlapEnergy(world, navigation, index, from, reach);
            if (OverlapEnergy(world, navigation, index, to, reach) < before)
            {
                return to;
            }

            FixVec2 half = from + ((to - from) / Fix.FromInt(2));
            return half != from && OverlapEnergy(world, navigation, index, half, reach) < before ? half : from;
        }

        /// <summary>
        /// „Energie překryvu“ jednotky <paramref name="index"/> na pozici
        /// <paramref name="at"/>: součet druhých mocnin zanoření do všech sousedů
        /// ve stejné vrstvě, v surových jednotkách (škála 1024²).
        /// </summary>
        /// <remarks>
        /// Čtverec se počítá z <c>Raw</c> hodnot v <c>long</c>, ne přes
        /// <c>Fix * Fix</c> – ten by mělké zanoření (např. 0,03² ≈ 0,0009, tedy
        /// méně než 1/1024) zaokrouhlil na nulu. Zanoření je nejvýš součet
        /// poloměrů, takže čtverce i jejich součet se do <c>long</c> vejdou s velkou rezervou.
        /// </remarks>
        internal static long OverlapEnergy(World world, NavigationRuntime navigation, int index, FixVec2 at, Fix reach)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            Entity self = entities[index];
            bool selfAir = navigation.IsAirLayer(self.MovementIndex);
            long sum = 0;
            navigation.Grid.GetCellRange(at, reach, out int minX, out int minY, out int maxX, out int maxY);
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    foreach (int other in navigation.Grid.GetCell(cx, cy))
                    {
                        Entity neighbour = entities[other];
                        if (other == index || navigation.IsAirLayer(neighbour.MovementIndex) != selfAir)
                        {
                            continue;
                        }

                        Fix minDistance = self.CollisionRadius + neighbour.CollisionRadius;
                        FixVec2 delta = at - neighbour.Position;
                        if (RawLengthSquared(delta) < minDistance.Raw * minDistance.Raw)
                        {
                            long depth = (minDistance - delta.Length()).Raw;
                            sum += depth * depth;
                        }
                    }
                }
            }

            return sum;
        }

        /// <summary>
        /// Směr uhnutí stojícího spojence před jdoucí jednotkou: „od ní“
        /// + kolmice k jejímu směru chůze na stranu, kde uhýbající stojí.
        /// </summary>
        /// <param name="away">Jednotkový vektor od jdoucí jednotky k uhýbající.</param>
        /// <param name="delta">Vektor od jdoucí jednotky k uhýbající (pro určení strany).</param>
        /// <param name="heading">Posun jdoucí jednotky v tomto kroku (směr chůze); nulový = jen „od ní“.</param>
        /// <param name="self">ID uhýbající jednotky.</param>
        /// <param name="mover">ID jdoucí jednotky.</param>
        private static FixVec2 SidestepDirection(FixVec2 away, FixVec2 delta, FixVec2 heading, EntityId self, EntityId mover)
        {
            if (heading == FixVec2.Zero)
            {
                return away;
            }

            // Kolmice doleva od směru chůze; vektorový součin říká, na které
            // straně uhýbající stojí (kladný = vlevo).
            FixVec2 left = new FixVec2(-heading.Y, heading.X).Normalized();
            long side = (heading.X.Raw * delta.Y.Raw) - (heading.Y.Raw * delta.X.Raw);
            bool goLeft = side > 0 || (side == 0 && self.Value < mover.Value);
            FixVec2 combined = away + (goLeft ? left : -left);
            return combined == FixVec2.Zero ? away : combined.Normalized();
        }

        /// <summary>
        /// Směr odstrčení pro dvě jednotky na PŘESNĚ stejném místě (nulový
        /// vektor mezi nimi nemá směr). Úhel se odvodí z dvojice ID, takže
        /// je na všech počítačích stejný; jednotka s nižším ID jde opačným
        /// směrem než ta s vyšším – dvojice se rozestoupí symetricky.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: žádná náhoda ani pořadí zpracování – jen ID.
        /// Násobení velkými prvočísly „rozhází“ úhly, aby se hromádka jednotek
        /// na jednom bodě rozestoupila do různých stran, ne všechny po jedné přímce.
        /// </remarks>
        private static FixVec2 CoincidentDirection(EntityId self, EntityId other)
        {
            const uint MixA = 73_856_093;
            const uint MixB = 19_349_663;

            int lower = Math.Min(self.Value, other.Value);
            int higher = Math.Max(self.Value, other.Value);
            uint mixed = unchecked(((uint)lower * MixA) ^ ((uint)higher * MixB));

            // FullTurn je mocnina dvou, takže maska = zbytek po dělení počtem úhlů.
            int angle = (int)(mixed & (FixMath.FullTurn - 1));
            FixVec2 direction = FixVec2.FromAngle(angle);
            return self.Value < other.Value ? -direction : direction;
        }

        /// <summary>
        /// Druhá mocnina délky v surových jednotkách (škála 1024²) – přesně,
        /// bez zaokrouhlení, které dělá <see cref="FixVec2.LengthSquared"/>.
        /// Na mapě 1024 × 1024 nejvýš ~2,2 · 10¹², do <c>long</c> se vejde.
        /// </summary>
        internal static long RawLengthSquared(FixVec2 v)
        {
            return checked(v.X.Raw * v.X.Raw + v.Y.Raw * v.Y.Raw);
        }
    }
}
