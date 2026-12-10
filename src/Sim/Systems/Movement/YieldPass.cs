using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Uhýbání spojenců (úkoly 3.4, 3.5 a 5.0): jednotka, které stojí v cestě
    /// spojenec s MENŠÍ předností (<see cref="MovePriority"/>; v rámci téhož
    /// rozkazu <see cref="GroupYield"/>), ho požádá o uhnutí; spojenec uhne
    /// na volné místo stranou, nebo couvne.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Žádost místo protlačení.</b> Krok jdoucí jednotky se ořízne o všechny
    /// jednotky (<see cref="UnitBlocking"/>) – nikdy nevkročí do překryvu.
    /// Kdo jí krok zablokoval a má menší přednost (stojící spojenec, jednotka
    /// s pozdějším rozkazem), dostane žádost. Po fázi řízení se žádosti
    /// vyřídí: požádaný uhne. Příští krok má jednotka s předností volno.
    /// Uvolnění prostoru tak předchází vstupu do něj – bez překryvu
    /// (v 3.4 se jdoucí jednotka do spojence nejdřív zanořila a odpuzování
    /// ho pak odtlačilo).
    /// </para>
    /// <para>
    /// <b>Kam uhnout</b> (pravidlo B: „uhnou na volnou sousední dlaždici, nebo
    /// couvnou“). Kandidáti v pořadí:
    /// 1) krok stranou (kolmo ke směru jednotky s předností) na stranu, kde
    ///    uhýbající už stojí – jen když je stranou volno na CELÉ uhnutí
    ///    z cesty (v úzké nebo plné chodbě to nejde);
    /// 2) krok stranou na druhou stranu;
    /// 3) šikmo vzad (stranou + ve směru jednotky s předností);
    /// 4) couvnutí přímo ve směru jednotky s předností;
    /// 5) když nic z toho nejde: proklouznutí šikmo dozadu kolem ní.
    /// (Zkoušeno i proklouznutí jako první možnost pro stojící spojence, aby
    /// zůstali blízko stanoviště: v plné chodbě je ale posílalo dovnitř
    /// procházející skupiny, kde se zaklínili mezi jdoucí jednotky.)
    /// Každý kandidát se ořízne o terén i o všechny jednotky – uhýbající
    /// do nikoho nevrazí.
    /// </para>
    /// <para>
    /// <b>Řetěz.</b> Když couvnutí blokuje další spojenec s menší předností
    /// (např. spoluhráč ze stejné skupiny za uhýbajícím), uhne NEJDŘÍV on
    /// (rekurze do hloubky), pak teprve uhýbající. Uhýbající přitom jedná
    /// s předností žadatele – proto smí odsunout i jednotky své skupiny.
    /// Celá skupina v úzké chodbě tak couvá najednou. Každá jednotka uhne
    /// v jednom kroku nejvýš jednou a hloubku řetězu omezuje
    /// <see cref="MovementTuning.MaxYieldChainDepth"/> (ochrana proti cyklu).
    /// </para>
    /// <para>
    /// <b>Stav:</b> jdoucí jednotka si zapamatuje, komu dává přednost
    /// (<see cref="Entity.GivingWayTo"/> u jiného rozkazu, <see cref="Entity.YieldingToUnit"/>
    /// u spoluhráče téhož rozkazu – úkol 5.0 A) a do jeho odchodu nejde k cíli.
    /// Stojící jednotka si zapamatuje stanoviště a pak se vrátí (<see cref="HomeReturn"/>).
    /// Žádosti samy jsou jen data jednoho kroku (vzniknou i zaniknou v něm),
    /// proto nejsou ve snapshotu.
    /// </para>
    /// <para>
    /// DETERMINISMUS: žádosti vznikají v řízení v pořadí EntityId a vyřizují
    /// se v pořadí, v jakém vznikly; rekurze prochází blokující jednotky
    /// v pevném pořadí mřížky. Při shodě stran rozhoduje dvojice ID.
    /// </para>
    /// </remarks>
    internal static class YieldPass
    {
        /// <summary>Bez žadatele.</summary>
        public const int NoRequester = -1;

        /// <summary>Stav uhýbání: jednotka se právě řeší (rekurze).</summary>
        private const byte InProgress = 1;

        /// <summary>Stav uhýbání: v tomto kroku vyřízeno.</summary>
        private const byte Done = 2;

        /// <summary>
        /// Zapíše žádosti o uhnutí od jednotky <paramref name="requester"/>
        /// pro ty z <paramref name="blockers"/>, kteří jsou její spojenci
        /// a mají menší přednost: pozdější rozkaz nebo stojící jednotka (pravidlo B,
        /// 3.4), nebo spoluhráč téhož rozkazu dál od cíle ve vzájemném zablokování
        /// (úkol 5.0 A, <see cref="GroupYield.ShouldRequest"/>). Má-li jednotka víc
        /// žadatelů, platí ten s největší předností (při shodě první).
        /// </summary>
        /// <returns>
        /// True, když krok blokovali JEN spojenci s menší předností (všichni
        /// dostali žádost). Žadatel pak v tomto kroku počká a nekličkuje kolem
        /// nich – uhnout mají oni. Kdyby kličkoval, vjel by v chodbě široké
        /// 2 dlaždice do volného pruhu, kam právě uhýbá protijdoucí, a obě
        /// skupiny by se promíchaly a zasekly (zjištěno ladicím výpisem).
        /// </returns>
        public static bool Request(World world, NavigationRuntime navigation, int requester, List<int> blockers)
        {
            bool onlyYielders = blockers.Count > 0;
            IReadOnlyList<Entity> entities = world.Entities;
            Entity asking = entities[requester];
            int priority = MovePriority.EffectiveOrder(asking);
            foreach (int blocker in blockers)
            {
                Entity blocked = entities[blocker];
                bool allies = world.AreAllies(asking.OwnerId, blocked.OwnerId);
                bool groupYield = false;
                if (!allies || MovePriority.OwnOrder(blocked) <= priority)
                {
                    groupYield = allies && GroupYield.ShouldRequest(world, navigation, asking, blocked);
                    if (!groupYield)
                    {
                        onlyYielders = false;
                        continue;
                    }

                    // Přednost ve skupině (5.0 A): žadatel na uhnutí NEČEKÁ, zkusí
                    // se kolem spoluhráče protáhnout. Spoluhráč může být zaklíněný
                    // (u vody, za ním další jednotka) a uhnout nemusí dokázat –
                    // čekání na něj byl nový deadlock (zjištěno ladicím výpisem
                    // v esíčku). Čekání pravidla B chrání protijdoucí skupiny
                    // v chodbě před promícháním; skupina jdoucí stejným směrem
                    // ho nepotřebuje.
                    onlyYielders = false;
                }

                int current = navigation.YieldRequester[blocker];
                if (current == NoRequester)
                {
                    navigation.YieldRequester[blocker] = requester;
                    navigation.YieldRequests.Add(blocker);
                }
                else if (priority < MovePriority.EffectiveOrder(entities[current]))
                {
                    navigation.YieldRequester[blocker] = requester;
                }
            }

            return onlyYielders;
        }

        /// <summary>Vyřídí všechny žádosti o uhnutí z tohoto kroku (v pořadí vzniku).</summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu.</param>
        /// <param name="maxRadius">Největší poloměr kolize.</param>
        /// <param name="maxSpeed">Největší rychlost (rezerva dosahu dotazů do mřížky).</param>
        public static void Run(World world, NavigationRuntime navigation, Fix maxRadius, Fix maxSpeed)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            List<int> requests = navigation.YieldRequests;

            // Seznam se během rekurze nemění (rekurze žádosti nepřidává), ale
            // pro jistotu se prochází podle indexu.
            for (int r = 0; r < requests.Count; r++)
            {
                int index = requests[r];
                int requester = navigation.YieldRequester[index];
                Entity asking = entities[requester];
                Yield(world, navigation, index, requester, requester, MovePriority.EffectiveOrder(asking), navigation.Headings[requester], 0, maxRadius, maxSpeed);
            }
        }

        /// <summary>
        /// Jednotka <paramref name="index"/> uhne jednotce <paramref name="pusher"/>
        /// s předností <paramref name="priority"/>, která jde směrem <paramref name="heading"/>.
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu.</param>
        /// <param name="index">Index uhýbající jednotky.</param>
        /// <param name="pusher">Index jednotky, které se uhýbá.</param>
        /// <param name="origin">Index jdoucí jednotky, která řetěz uhýbání vyvolala (žadatel).</param>
        /// <param name="priority">Přednost, se kterou uhýbající jedná (účinné číslo rozkazu žadatele).</param>
        /// <param name="heading">Směr jednotky s předností.</param>
        /// <param name="depth">Hloubka řetězu.</param>
        /// <param name="maxRadius">Největší poloměr kolize.</param>
        /// <param name="maxSpeed">Největší rychlost.</param>
        private static void Yield(World world, NavigationRuntime navigation, int index, int pusher, int origin, int priority, FixVec2 heading, int depth, Fix maxRadius, Fix maxSpeed)
        {
            if (navigation.YieldState[index] != 0 || depth > MovementTuning.MaxYieldChainDepth)
            {
                return;
            }

            navigation.YieldState[index] = InProgress;
            IReadOnlyList<Entity> entities = world.Entities;
            Entity self = entities[index];
            FixVec2 from = self.Position;
            FixVec2 pusherPosition = entities[pusher].Position;
            Fix step = self.MoveSpeed;

            // Jdoucí jednotka si zapamatuje, komu dává přednost: jinému rozkazu
            // (pravidlo B), nebo – je-li „priority“ číslo jejího vlastního rozkazu –
            // spoluhráči, který je blíž cíli (úkol 5.0 A). Žádost se stejným
            // číslem rozkazu jinak vzniknout nemůže: pravidlo B žádá jen jednotky
            // s VĚTŠÍM vlastním číslem.
            if (self.HasMoveTarget && self.MoveOrderId == priority)
            {
                self.StartYieldingTo(entities[pusher].Id.Value, world.CurrentTick);
            }
            else
            {
                self.GiveWayTo(priority);
            }

            if (step > Fix.Zero)
            {
                FixVec2 direction = UnitDirection(heading, from - pusherPosition);
                FixVec2 moved = ChooseMove(world, navigation, index, pusher, origin, priority, from, pusherPosition, direction, step, depth, maxRadius, maxSpeed);

                if (moved != from)
                {
                    self.Position = moved;

                    // Stojící jednotka: vrátit se, nebo zůstat (pravidlo 4.8). Platí
                    // i pro dorazivší jednotku – jejím stanovištěm je cílové místo.
                    if (!self.HasMoveTarget)
                    {
                        RememberHome(world, self, from, entities[origin]);
                    }
                }
            }

            navigation.YieldState[index] = Done;
        }

        /// <summary>
        /// Vybere uhnutí: stranou, šikmo vzad, nebo couvnutí (viz poznámka u třídy).
        /// </summary>
        private static FixVec2 ChooseMove(World world, NavigationRuntime navigation, int index, int pusher, int origin, int priority, FixVec2 from, FixVec2 pusherPosition, FixVec2 heading, Fix step, int depth, Fix maxRadius, Fix maxSpeed)
        {
            Entity self = world.Entities[index];
            Fix reach = self.CollisionRadius + maxRadius + step + maxSpeed;

            // Strana: ta, na které uhýbající vůči směru jednotky s předností už je.
            FixVec2 left = new FixVec2(-heading.Y, heading.X);
            FixVec2 relative = from - pusherPosition;
            long side = (heading.X.Raw * relative.Y.Raw) - (heading.Y.Raw * relative.X.Raw);
            bool preferLeft = side > 0 || (side == 0 && self.Id.Value < world.Entities[pusher].Id.Value);
            FixVec2 preferred = preferLeft ? left : -left;
            Fix lateralBefore = Fix.Abs(FixVec2.Cross(heading, relative));

            // 1) a 2) Krok stranou – jen když se dá z cesty uhnout CELÁ: ve
            // vzdálenosti potřebné k opuštění „pruhu“ jednotky s předností
            // (součet poloměrů napříč jejím směrem) musí být volno. Jinak by
            // uhýbající jen ukročil ke stěně, cestu neuvolnil a řetěz couvání
            // by skončil bezúčelným úkrokem (zjištěno ladicím výpisem v plné chodbě).
            // Rezerva (MovementTuning.YieldClearance): bez ní jednotka těsně na
            // okraji pruhu uhýbala po 1/1024 dlaždice donekonečna, protože se
            // směr procházející jednotky v každém kroku nepatrně změnil
            // (zjištěno ladicím výpisem).
            Fix needed = self.CollisionRadius + world.Entities[pusher].CollisionRadius + MovementTuning.YieldClearance - lateralBefore;
            foreach (FixVec2 sideways in new[] { preferred, -preferred })
            {
                if (needed > Fix.Zero && CanStandAt(world, navigation, index, from, from + (sideways * needed), reach))
                {
                    // Dílčí krok se může zablokovat i při volném cíli – pak zkusit
                    // další možnosti (jinak by se šikmý krok ani couvnutí s řetězem
                    // vůbec nezkusily; zjištěno ladicím výpisem).
                    FixVec2 stepped = TryMove(world, navigation, index, from, sideways * Fix.Min(step, needed), reach);
                    if (stepped != from)
                    {
                        return stepped;
                    }
                }
            }

            // 3) Šikmo vzad – musí posunout ve směru jednotky s předností aspoň o čtvrt kroku.
            Fix quarterStep = step / 4;
            foreach (FixVec2 sideways in new[] { preferred, -preferred })
            {
                FixVec2 diagonal = (heading + sideways).Normalized();
                FixVec2 moved = TryMove(world, navigation, index, from, diagonal * step, reach);
                if (FixVec2.Dot(moved - from, heading) >= quarterStep)
                {
                    return moved;
                }
            }

            // 4) Couvnutí (s řetězem).
            FixVec2 backed = BackOff(world, navigation, index, origin, priority, from, heading, step, depth, reach, maxRadius, maxSpeed);
            if (backed != from)
            {
                return backed;
            }

            // 5) Proklouznutí kolem, když nejde nic jiného.
            return SlipPast(world, navigation, index, from, pusherPosition, heading, preferred, lateralBefore, step, reach);
        }

        /// <summary>
        /// Proklouznutí KOLEM jednotky s předností: šikmo stranou a proti jejímu
        /// směru. V plné chodbě se spojenci jinak jen hromadili před procházející
        /// skupinou, až se zaklínili (granulární zaseknutí, zjištěno ladicím
        /// výpisem); takhle se dostanou za ni – jako dva proudy lidí, které se
        /// v davu protnou. Přijme se jen pohyb, který posune stranou od její dráhy.
        /// </summary>
        private static FixVec2 SlipPast(World world, NavigationRuntime navigation, int index, FixVec2 from, FixVec2 pusherPosition, FixVec2 heading, FixVec2 preferred, Fix lateralBefore, Fix step, Fix reach)
        {
            foreach (FixVec2 sideways in new[] { preferred, -preferred })
            {
                FixVec2 slip = (sideways - heading).Normalized();
                FixVec2 moved = TryMove(world, navigation, index, from, slip * step, reach);
                if (moved != from && Fix.Abs(FixVec2.Cross(heading, moved - pusherPosition)) > lateralBefore)
                {
                    return moved;
                }
            }

            return from;
        }

        /// <summary>
        /// Couvnutí ve směru jednotky s předností. Kdo ho blokuje a má menší
        /// přednost, uhne nejdřív (řetěz, rekurze do hloubky).
        /// </summary>
        private static FixVec2 BackOff(World world, NavigationRuntime navigation, int index, int origin, int priority, FixVec2 from, FixVec2 heading, Fix step, int depth, Fix reach, Fix maxRadius, Fix maxSpeed)
        {
            Entity self = world.Entities[index];
            FixVec2 back = TerrainCollision.Move(world.Map, world.Obstacles.Tiles, self.MovementIndex, navigation.IsAirLayer(self.MovementIndex), from, from + (heading * step));
            var blockers = new List<int>();
            UnitBlocking.Clip(world, navigation, index, from, back, BlockingMode.AllUnitsCurrent, reach, blockers);
            foreach (int blocker in blockers)
            {
                Entity blocked = world.Entities[blocker];
                // Řetěz pravidla B: kdo má menší přednost než žadatel. Řetěz
                // přednosti ve skupině (5.0 A): spoluhráč téhož rozkazu, který je
                // od cíle dál než uhýbající – řetěz jde jen směrem od cíle.
                bool chain = MovePriority.OwnOrder(blocked) > priority
                    || (self.MoveOrderId == priority && GroupYield.MayPushInChain(world, navigation, self, blocked));
                if (world.AreAllies(self.OwnerId, blocked.OwnerId) && chain)
                {
                    // Článek řetězu couvá ve stejném směru jako ten, kdo ho tlačí.
                    // (Zkoušen i směr „pryč od tlačícího“: u souseda šikmo vzadu
                    // ale vedl zpátky do procházející skupiny a řetěz se zasekl.)
                    Yield(world, navigation, blocker, index, origin, priority, heading, depth + 1, maxRadius, maxSpeed);
                }
            }

            return TryMove(world, navigation, index, from, heading * step, reach);
        }

        /// <summary>
        /// Dá se z <paramref name="from"/> dojít PŘÍMO na <paramref name="target"/>
        /// (terén nic neusekne a nikdo nepřekáží)?
        /// </summary>
        private static bool CanStandAt(World world, NavigationRuntime navigation, int index, FixVec2 from, FixVec2 target, Fix reach)
        {
            Entity self = world.Entities[index];
            FixVec2 reached = TerrainCollision.Move(world.Map, world.Obstacles.Tiles, self.MovementIndex, navigation.IsAirLayer(self.MovementIndex), from, target);
            return reached == target
                && UnitBlocking.Clip(world, navigation, index, from, target, BlockingMode.AllUnitsCurrent, reach + Fix.One, null) == target;
        }

        /// <summary>
        /// Posun o <paramref name="offset"/>, ořezaný o terén a o všechny jednotky.
        /// Když nejde celý ani po sklouznutí, zkusí polovinu, čtvrtinu…
        /// (až 1/<see cref="MovementTuning.PartialMoveMaxDivisor"/>).
        /// </summary>
        /// <remarks>
        /// Proč zkracovat: v chodbě stojí jednotky „cik-cak“ v obou pruzích
        /// a článek řetězu couvání má za sebou volno často jen na kus kroku.
        /// Ořez celým krokem pak vrátil „nepohnout se“ a řetěz se zastavil;
        /// skupina 20 jednotek tak nemohla couvnout vůbec (zjištěno ladicím
        /// výpisem, tools/Benchmark arrival).
        /// </remarks>
        private static FixVec2 TryMove(World world, NavigationRuntime navigation, int index, FixVec2 from, FixVec2 offset, Fix reach)
        {
            Entity self = world.Entities[index];
            bool air = navigation.IsAirLayer(self.MovementIndex);
            for (int divisor = 1; divisor <= MovementTuning.PartialMoveMaxDivisor; divisor *= 2)
            {
                FixVec2 target = TerrainCollision.Move(world.Map, world.Obstacles.Tiles, self.MovementIndex, air, from, from + (offset / Fix.FromInt(divisor)));
                FixVec2 moved = UnitBlocking.Clip(world, navigation, index, from, target, BlockingMode.AllUnitsCurrent, reach, null);
                if (moved != from)
                {
                    return moved;
                }
            }

            return from;
        }

        /// <summary>
        /// Stojící jednotka právě uhnula: rozhodne, zda se bude vracet na stanoviště
        /// (pravidlo 4.8 – průchod vs. příchod).
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="self">Uhnutá stojící jednotka.</param>
        /// <param name="from">Kde stála před uhnutím.</param>
        /// <param name="origin">Jdoucí jednotka, která uhnutí vyvolala.</param>
        /// <remarks>
        /// Spojenec „přichází“, když je jeho cíl (společný cíl, nebo už přidělené
        /// cílové místo) blíž než R (<see cref="Data.MovementRules.ArrivingRadius"/>)
        /// od stanoviště uhnuté jednotky – zůstane pak v jejím okolí stát a návrat
        /// by vedl jen k přetlačování. Uhnutá jednotka se nevrací a jejím novým
        /// stanovištěm je aktuální pozice (žádné stanoviště = stojí, kde je).
        /// Jinak spojenec „prochází“: jednotka si zapamatuje, kde stála (jen při
        /// prvním uhnutí – další uhýbání stanoviště nemění), a po průchodu se vrátí.
        /// </remarks>
        internal static void RememberHome(World world, Entity self, FixVec2 from, Entity origin)
        {
            FixVec2 home = self.HasHome ? self.Home : from;
            if (IsArriving(world, origin, home))
            {
                self.ClearHome();
                return;
            }

            if (!self.HasHome)
            {
                self.SetHome(from, MovementTuning.ReturnTimeoutTicks);
            }
        }

        /// <summary>Přichází jednotka <paramref name="mover"/> k místu <paramref name="home"/> (pravidlo 4.8)?</summary>
        internal static bool IsArriving(World world, Entity mover, FixVec2 home)
        {
            if (!mover.HasMoveTarget)
            {
                return false;
            }

            Fix radius = world.Map.Movement.ArrivingRadius;
            return Separation.RawLengthSquared(mover.MoveTarget - home) <= radius.Raw * radius.Raw;
        }

        /// <summary>
        /// Jednotkový směr jednotky s předností; když nešla (nulový směr),
        /// směr „od ní“; když stojí přesně na sobě, pevný směr +X.
        /// </summary>
        private static FixVec2 UnitDirection(FixVec2 heading, FixVec2 away)
        {
            if (heading != FixVec2.Zero)
            {
                return heading;
            }

            return away != FixVec2.Zero ? away.Normalized() : FixVec2.UnitX;
        }
    }
}
