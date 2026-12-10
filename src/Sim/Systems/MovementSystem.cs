using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Movement;
using Rts.Sim.Systems.Pathfinding;

namespace Rts.Sim.Systems
{
    /// <summary>
    /// Systém pohybu: každý krok posune jednotky po jejich cestě (A*, flow
    /// field nebo přímý let), rozhodne, kdo dorazil, a odsune od sebe
    /// překrývající se jednotky.
    /// </summary>
    /// <remarks>
    /// <para>
    /// „Systém“ ve smyslu entity-component-system: bezstavová logika, která
    /// jednou za krok projde entity a upraví jejich data. Sám si nic nepamatuje –
    /// veškerý stav je ve <see cref="World"/>, takže ho snapshot zachytí celý.
    /// Pomocná pole a mřížka v <see cref="NavigationRuntime"/> jsou jen odvozená data.
    /// </para>
    /// <para>
    /// <b>Pořadí fází v kroku</b> (DETERMINISMUS: pevné):
    /// 1) zachytit pozice a „kdo už dorazil“, postavit prostorovou mřížku,
    ///    určit, kdo čeká s návratem (<see cref="HomeReturn.ComputeWaiting"/>),
    ///    kdo drží přednost dřívějšímu rozkazu (<see cref="MovePriority.ComputeHolding"/>)
    ///    a kdo uhýbá spoluhráči blíž k cíli (<see cref="GroupYield.ComputeHolding"/>, úkol 5.0 A);
    /// 2) řízení (steering): každá jdoucí jednotka v pořadí EntityId si v okruhu
    ///    příchodu vezme cílové místo (3.7), určí bod, kam míří, a posune se
    ///    o svou rychlost – ale ne do žádné jiné jednotky (<see cref="UnitBlocking"/> –
    ///    nanejvýš zpomalí); spojence s menší předností, kteří ji zablokovali,
    ///    požádá o uhnutí; jednotka, která drží přednost, stojí; stojící
    ///    jednotka, která dřív uhnula spojenci, udělá krok zpět na stanoviště
    ///    (<see cref="HomeReturn"/>);
    /// 3) vyřídit žádosti o uhnutí (<see cref="YieldPass"/>, pravidlo B a úkol 3.4);
    /// 4) znovu postavit mřížku z nových pozic a provést odpuzování
    ///    (<see cref="Separation"/>) – jen záchranná síť pro vzácné překryvy;
    /// 5) smazat skupiny pohybu a cache cílových míst, které už nikdo nepoužívá.
    /// </para>
    /// <para>
    /// <b>Kam jednotka míří.</b> Na další dlaždici cesty – a to z dlaždice,
    /// která je s ní „krokově sousední“ (<see cref="TerrainCollision.CanStep"/>).
    /// Přímka do sousední dlaždice vede jen přes průchozí terén, takže jednotka
    /// nikdy „neřízne“ roh skály. Když ji odpuzování vytlačí jinam, systém
    /// to pozná a cestu opraví (A*), nebo si na flow fieldu přečte nový směr.
    /// Na flow fieldu míří jednotka dál dopředu ve směru pole (úkol 5.0 B,
    /// <see cref="TryGetLookaheadAim"/>) – v ohybech se tak trasy sousedních
    /// jednotek nesbíhají do jednoho bodu.
    /// </para>
    /// <para>
    /// <b>Příchod skupiny</b> (pravidla 3.6–3.10, CLAUDE.md „Cílová místa
    /// a příchod skupiny“) – dvě fáze:
    /// 1) cesta: jednotka jde jen ke SPOLEČNÉMU cíli rozkazu (flow field / A*),
    ///    bez cílového místa (<see cref="Entity.SlotIndex"/> = <see cref="Entity.NoSlot"/>);
    /// 2) příchod: jakmile vstoupí do okruhu příchodu (poloměr shluku obsazených
    ///    míst + rezerva z dat), vezme si volné místo nejblíž středu
    ///    (<see cref="ArrivalSlots.Choose"/>), najde si na něj krátkou cestu A*
    ///    a dorazí, když na ně přesně dojde. Obsazené místo je její stanoviště.
    /// Záloha 3.9 (pravidlo 3.3): jednotka, která se ke svému místu nepřiblížila
    /// <see cref="MovementTuning.ArrivalPatienceTicks"/> kroků po sobě, je uvnitř
    /// poloměru shluku a dotýká se dorazivšího spoluhráče, dorazí tam, kde je;
    /// místo se uvolní (může být trvale obsazené, např. stojícím nepřítelem).
    /// </para>
    /// </remarks>
    public static class MovementSystem
    {
        /// <summary>Nejkratší míření dopředu (½ dlaždice) – kratší už nemá smysl, použije se střed sousední dlaždice.</summary>
        private static readonly Fix MinLookahead = Fix.Half;
        /// <summary>
        /// Cena cesty jdoucí jednotky k cíli (jednotky <see cref="PathCostTable"/>)
        /// – „postup na trase“ z úkolu 5.0 A. Pro testy, ladění a AI.
        /// </summary>
        /// <returns>Cena, nebo <see cref="long.MaxValue"/>, když jednotka cestu nezná (stojí, letí přímo).</returns>
        public static long PathProgressCost(World world, Entity entity)
        {
            return GroupYield.ProgressCost(world, world.Navigation, entity);
        }

        /// <summary>
        /// Funkce priority přednosti ve skupině (úkol 5.0 A) a rozbití vzájemného
        /// čekání (3.12): záporné číslo, když má přednost <paramref name="a"/>
        /// (menší cena cesty, při shodě nižší EntityId), kladné, když <paramref name="b"/>.
        /// </summary>
        public static int CompareProgress(World world, Entity a, Entity b)
        {
            return GroupYield.Compare(world, world.Navigation, a, b);
        }

        /// <summary>Provede jeden krok pohybu všech entit.</summary>
        public static void Step(World world)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            int count = entities.Count;
            if (count == 0)
            {
                world.RemoveUnusedMoveGroups();
                return;
            }

            NavigationRuntime navigation = world.Navigation;
            navigation.EnsureCapacity(count);
            FixVec2[] positions = navigation.Positions;
            int[] arrivedOrders = navigation.ArrivedOrders;

            // 1) Zachycení stavu na začátku kroku. Pravidlo příchodu čte jen tato
            // data, ne pozice už posunuté v tomto kroku – výsledek tak nezávisí
            // na tom, kdo se pohnul dřív.
            Fix maxRadius = Fix.Zero;
            Fix maxSpeed = Fix.Zero;
            Dictionary<int, int> arrivedCounts = navigation.ArrivedCounts;
            arrivedCounts.Clear();
            for (int i = 0; i < count; i++)
            {
                Entity entity = entities[i];
                positions[i] = entity.Position;
                navigation.StepStartPositions[i] = entity.Position;
                navigation.Headings[i] = FixVec2.Zero;
                navigation.YieldRequester[i] = YieldPass.NoRequester;
                navigation.YieldState[i] = 0;
                maxSpeed = Fix.Max(maxSpeed, entity.MoveSpeed);
                // Dorazivší se počítají po skupinách cílových míst (u běžného rozkazu
                // = číslo rozkazu, u bodu shromáždění společná skupina budovy).
                arrivedOrders[i] = entity.HasMoveTarget ? 0 : entity.ArrivalGroupId;
                maxRadius = Fix.Max(maxRadius, entity.CollisionRadius);

                if (arrivedOrders[i] != 0)
                {
                    arrivedCounts.TryGetValue(arrivedOrders[i], out int arrived);
                    arrivedCounts[arrivedOrders[i]] = arrived + 1;
                }
            }

            navigation.Grid.Build(positions, count);
            navigation.YieldRequests.Clear();
            navigation.ClearOccupancy();

            // Rezerva dosahu dotazů do mřížky (postavené ze začátku kroku): jednotka
            // se v kroku může posunout DVAKRÁT – vlastním krokem v řízení a pak
            // uhnutím na žádost pozdější jednotky. S rezervou jen jednoho kroku
            // vypadl takový soused z hledané oblasti a vznikl překryv (zjištěno
            // testem čelního střetu).
            Fix reachMargin = maxSpeed * 2;
            HomeReturn.ComputeWaiting(world, navigation, maxRadius);
            MovePriority.ComputeHolding(world, navigation, maxRadius, reachMargin);
            GroupYield.ComputeHolding(world, navigation);

            // 2) Řízení. DETERMINISMUS: v pořadí EntityId (pořadí seznamu entit).
            // Jednotky se posouvají postupně a ty pozdější vidí už posunuté
            // dřívější – pořadí je ale pevné, takže výsledek je všude stejný.
            for (int i = 0; i < count; i++)
            {
                Entity entity = entities[i];
                if (entity.HasMoveTarget)
                {
                    Steer(world, navigation, i, entity, maxRadius, reachMargin);
                }
                else if (entity.HasHome)
                {
                    HomeReturn.Step(world, navigation, i, entity, reachMargin, maxRadius);
                }
            }

            // 3) Uhýbání na žádost. Mřížka je pořád ze začátku kroku – dosah
            // dotazů má rezervu reachMargin, kterou se jednotky mohly od té doby posunout.
            YieldPass.Run(world, navigation, maxRadius, reachMargin);

            // 4) Odpuzování z nových pozic.
            for (int i = 0; i < count; i++)
            {
                positions[i] = entities[i].Position;
            }

            navigation.Grid.Build(positions, count);
            Separation.Apply(world, navigation, maxRadius);

            // 5) Úklid skupin a cache míst rozkazů, jejichž jednotky všechny dorazily.
            world.RemoveUnusedMoveGroups();
            navigation.PruneSlotLayouts(entities);
        }

        /// <summary>Jeden krok řízení jednotky: příchod, výběr bodu, posun.</summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu.</param>
        /// <param name="index">Index jednotky.</param>
        /// <param name="entity">Jednotka.</param>
        /// <param name="maxRadius">Největší poloměr kolize.</param>
        /// <param name="maxSpeed">Rezerva dosahu – jak daleko se jiné jednotky mohly od sestavení mřížky posunout (2 × největší rychlost).</param>
        private static void Steer(World world, NavigationRuntime navigation, int index, Entity entity, Fix maxRadius, Fix maxSpeed)
        {
            if (navigation.Holding[index])
            {
                // Pravidlo B: jednotka (nebo její skupina) dává přednost dřívějšímu
                // rozkazu, který je pořád blízko – nejde k cíli, případné uhnutí
                // přijde jako žádost. Totéž při uhýbání spoluhráči blíž k cíli
                // (úkol 5.0 A). Čekání se počítá jako krok bez přiblížení k cíli –
                // i taková jednotka může rozkaz vzdát (GiveUpIfStuck, strop 4.9a).
                entity.CountBlockedTick();
                GiveUpIfStuck(world, entity, holding: true);
                return;
            }

            Map map = world.Map;
            TileCoord tile = TileCoord.FromPosition(entity.Position);
            TryTakeSlot(world, navigation, index, entity, tile, maxRadius);
            if (!TryGetAim(world, navigation, entity, tile, out FixVec2 aim, out bool isFinal))
            {
                // Cesta přestala existovat (nemělo by nastat) – raději zastavit, než bloudit.
                entity.Stop();
                return;
            }

            // Rychlost podle terénu, na kterém jednotka stojí (CLAUDE.md, sekce 4):
            // např. pozemní jednotka v mělké vodě 50 %.
            int percent = map.GetSpeedPercent(entity.MovementIndex, tile.X, tile.Y);
            Fix speed = entity.MoveSpeed * percent / MovementTuning.HundredPercent;

            FixVec2 toAim = aim - entity.Position;
            FixVec2 desired;
            bool reachesAim = Separation.RawLengthSquared(toAim) <= speed.Raw * speed.Raw;
            if (reachesAim)
            {
                // Přichycení (snap): bez něj by jednotka kvůli zaokrouhlení
                // fixed-pointu cíl skoro nikdy netrefila přesně a kmitala kolem něj.
                // Porovnání druhých mocnin je přesné a bez odmocniny.
                desired = aim;
            }
            else
            {
                desired = entity.Position + toAim.Normalized() * speed;
            }

            if (toAim != FixVec2.Zero)
            {
                navigation.Headings[index] = toAim.Normalized();
            }

            FixVec2 moved = TerrainCollision.Move(map, world.Obstacles.Tiles, entity.MovementIndex, navigation.IsAirLayer(entity.MovementIndex), entity.Position, desired);

            // Tvrdé kolize (úkol 3.5): do žádné jednotky se nevkročí – jednotka
            // nanejvýš zpomalí nebo sklouzne. Nepřátelé blokují průchod (rozkaz
            // zůstává, zablokovaná jednotka tlačí dál); spojenci s menší
            // předností dostanou žádost o uhnutí.
            Fix reach = entity.CollisionRadius + maxRadius + speed + maxSpeed;
            List<int> blockers = navigation.Blockers;
            blockers.Clear();
            moved = UnitBlocking.Clip(world, navigation, index, entity.Position, moved, BlockingMode.AllUnitsCurrent, reach, blockers);
            FixVec2 previous = entity.Position;
            if (YieldPass.Request(world, navigation, index, blockers)
                && entity.BlockedTicks < MovementTuning.YieldWaitPatienceTicks)
            {
                // Cestu blokují jen spojenci, kteří teď uhnou – počkat, nekličkovat.
                // Po YieldWaitPatienceTicks zablokování už nečeká (uhnout zřejmě
                // nemají kam) a zkusí sklouznout kolem nich; žádosti platí dál.
                moved = previous;
            }
            else if (moved != desired && IsQueuedInNarrowPassage(world, navigation, index, entity, desired - previous, blockers))
            {
                // Zástup v úzkém průchodu: jednotka zablokovaná spoluhráčem před
                // sebou ho bokem nepředbíhá (viz IsQueuedInNarrowPassage).
                moved = previous;
            }

            entity.Position = moved;

            if (isFinal && reachesAim && moved == aim)
            {
                // Došla na své cílové místo (nebo ve fázi 1 přímo do společného
                // cíle) – místo zůstane obsazené, je to její stanoviště.
                entity.Arrive(keepSlot: true);
                return;
            }

            // Počítadlo kroků bez přiblížení k cílovému místu („nepřiblížila
            // se“ = o méně než čtvrtinu rychlosti; délka kroku nestačí – jednotka
            // se může posouvat podél překážky). Blokuje-li ji NEPŘÍTEL, počítadlo
            // se nemění: zablokovaná jednotka tlačí dál (úkol 3.4).
            FixVec2 toTarget = entity.MoveTarget - previous;
            bool blocked = toTarget == FixVec2.Zero
                || FixVec2.Dot(moved - previous, toTarget.Normalized()) * MovementTuning.BlockedProgressDivisor < speed;
            if (!blocked)
            {
                entity.ResetBlockedTicks();
                return;
            }

            if (IsBlockedByEnemy(world, entity, blockers))
            {
                return;
            }

            entity.CountBlockedTick();

            // Záloha 3.9 (pravidlo 3.3): ke svému místu se nepřiblížila
            // ArrivalPatienceTicks kroků, je uvnitř poloměru shluku a dotýká se
            // dorazivšího spoluhráče → dorazí, kde je; místo se uvolní.
            if (entity.BlockedTicks >= MovementTuning.ArrivalPatienceTicks
                && IsInsideArrivedCluster(navigation, entity)
                && TouchesArrivedOrderMate(world.Entities, navigation, index, entity, maxRadius))
            {
                entity.Arrive(keepSlot: false);
                return;
            }

            GiveUpIfStuck(world, entity, holding: false);
        }

        /// <summary>
        /// Vzdání rozkazu – dvě pojistky, obě zastaví jednotku, kde je:
        /// 1) u cíle: nepřiblížila se ke svému místu <see cref="MovementTuning.GiveUpTicks"/>
        ///    kroků po sobě a je od něj blíž než <see cref="MovementTuning.GiveUpRadius"/>;
        /// 2) kdekoli – tvrdý strop 4.9a: DRŽÍ přednost dřívějšímu rozkazu
        ///    (pravidlo B) nebo spoluhráči blíž k cíli (úkol 5.0 A) a nepřiblížila
        ///    se k cíli <see cref="MovementTuning.HardWaitCapTicks"/> kroků (2 min) po sobě.
        /// </summary>
        /// <param name="world">Svět (současný krok).</param>
        /// <param name="entity">Jdoucí jednotka.</param>
        /// <param name="holding">True, když jednotka v tomto kroku dává přednost (pravidlo B) nebo uhýbá spoluhráči (5.0 A).</param>
        /// <remarks>
        /// Proč: cílová místa RŮZNÝCH rozkazů do stejného místa se fyzicky
        /// překrývají. Bez této pojistky se dav s mnoha rozkazy do malého
        /// prostoru nikdy neustálil – pozdější rozkaz žádal dřívější o uhnutí,
        /// dorazivší se vracel na své místo, dokola (zjištěno testem hustoty).
        /// Daleko od cíle pojistka neplatí – fronta u úzké mezery nebo skupina
        /// couvající chodbou (pravidlo B) čeká dlouho, ale svůj rozkaz splní.
        /// (Zkoušena i druhá, delší pojistka daleko od cíle: jednotky, které
        /// dávají přednost nebo tlačí do nepřátel, pak rozkaz vzdávaly.)
        /// Strop 4.9a je proto dlouhý (2 min) a platí JEN pro čekání při dávání
        /// přednosti (pravidlo B), které by jinak mohlo trvat věčně – např. když
        /// skupina s předností sama stojí před nepřáteli a ustupující skupina
        /// za ní nemá kam couvnout. Po vzdání je jednotka stojící, takže
        /// skupině s předností uhne (3.4). Na frontu za vlastní skupinou ani za
        /// dřívějším rozkazem, který tlačí do nepřátel, se strop NEVZTAHUJE:
        /// podle 3.4 celá zablokovaná skupina tlačí dál a rozkaz nevzdává
        /// (s obecným stropem by zadní část skupiny po 2 min rozkaz vzdala).
        /// <para>
        /// U uhýbání spoluhráči (úkol 5.0 A) se strop počítá od začátku uhýbání
        /// (<see cref="Entity.YieldingSince"/>), ne z <see cref="Entity.BlockedTicks"/>:
        /// ty zahrnují i předchozí čekání ve frontě, takže jednotka, která po
        /// dvou minutách fronty uhnula na jediný krok, by rozkaz vzdala hned.
        /// </para>
        /// </remarks>
        private static void GiveUpIfStuck(World world, Entity entity, bool holding)
        {
            Fix radius = MovementTuning.GiveUpRadius;
            bool nearTarget = entity.BlockedTicks >= MovementTuning.GiveUpTicks
                && Separation.RawLengthSquared(entity.Position - entity.MoveTarget) <= radius.Raw * radius.Raw;
            int heldTicks = entity.YieldingToUnit != 0
                ? System.Math.Min(entity.BlockedTicks, world.CurrentTick - entity.YieldingSince)
                : entity.BlockedTicks;
            if (nearTarget || (holding && heldTicks >= MovementTuning.HardWaitCapTicks))
            {
                entity.Arrive(keepSlot: false);
            }
        }

        /// <summary>
        /// Pravidla 3.7 a 3.8: jednotka ve fázi 1 (bez místa), která vstoupila do
        /// okruhu příchodu, si vezme volné cílové místo nejblíž středu a najde
        /// si na ně krátkou cestu A*.
        /// </summary>
        /// <remarks>
        /// Okruh příchodu = poloměr shluku OBSAZENÝCH míst (roste s √počtu,
        /// <see cref="ArrivalSlots.ClusterRadius"/>) + rezerva z dat
        /// (<see cref="Data.MovementRules.ArrivalRingExtra"/>). Obsazená místa
        /// (dorazivší i ta, na která už někdo jde) lépe než počet dorazivších
        /// odpovídají skutečné velikosti shluku, ke kterému jednotka přichází.
        /// DETERMINISMUS: volá se v řízení v pořadí EntityId – kdo vstoupí do
        /// okruhu ve stejném kroku, vybírá dřív s nižším ID.
        /// </remarks>
        private static void TryTakeSlot(World world, NavigationRuntime navigation, int index, Entity entity, TileCoord tile, Fix maxRadius)
        {
            if (entity.SlotIndex != Entity.NoSlot || entity.SlotCount == 0)
            {
                return;
            }

            // Levná předběžná kontrola: dál než největší možný okruh (všechna
            // místa obsazená) → obsazenost vůbec nepočítat.
            Fix extra = world.Map.Movement.ArrivalRingExtra;
            long distanceSquared = Separation.RawLengthSquared(entity.Position - entity.ArrivalCenter);
            Fix largest = ArrivalSlots.ClusterRadius(entity.SlotSpacing, entity.SlotCount) + extra;
            if (distanceSquared > largest.Raw * largest.Raw)
            {
                return;
            }

            FixVec2[] layout = navigation.GetSlotLayout(entity);
            SlotOccupancy occupancy = navigation.GetOccupancy(world.Entities, entity, layout);
            Fix ring = ArrivalSlots.ClusterRadius(entity.SlotSpacing, occupancy.OccupiedCount) + extra;
            if (distanceSquared > ring.Raw * ring.Raw
                && !TouchesArrivedOrderMate(world.Entities, navigation, index, entity, maxRadius))
            {
                // Mimo okruh. Výjimka: dotýká se dorazivšího spoluhráče = je
                // u okraje shluku, i když je shluk větší, než odpovídá ideálnímu
                // kruhu (u zdi, za brodem) – bez ní fronta před takovým shlukem
                // nedostala místo nikdy (zjištěno měřením davu 200 jednotek).
                return;
            }

            // Pravidlo 3.10: jen místa, která tým nezná jako zakrytá objektem
            // (rozložení míst je statické, znalost se filtruje až tady).
            int[] known = world.KnownObstacles(world.TeamOf(entity.OwnerId));
            // Sdílená skupina bodu shromáždění (úkol 4.4, skupina ≠ rozkaz) má míst
            // „do zásoby“ (limit populace), jednotky ale přicházejí postupně. Bez
            // omezení by výběr elipsou (3.8) dal přicházející jednotce i vzdálené
            // místo na spojnici k ní a shluk by se natáhl do řady směrem k budově
            // (zjištěno testem). Proto se vybírá jen z prvních N míst, kde N = počet
            // jednotek skupiny – jako u běžného rozkazu, který má právě tolik míst.
            int candidates = entity.ArrivalGroupId != entity.MoveOrderId
                ? System.Math.Min(layout.Length, occupancy.MemberCount)
                : layout.Length;
            int slot = ArrivalSlots.Choose(layout, occupancy.Occupied, entity.Position, entity.ArrivalCenter, navigation.IsAirLayer(entity.MovementIndex) ? null : known, world.Map.Width, candidates);
            if (slot == Entity.NoSlot)
            {
                // Vše obsazené – jít dál ke středu, zastaví ji záloha 3.9 u shluku.
                return;
            }

            occupancy.Occupy(slot);
            FixVec2 point = layout[slot];
            entity.AssignSlot(slot, point);
            entity.ResetBlockedTicks();
            if (navigation.IsAirLayer(entity.MovementIndex))
            {
                return;
            }

            TileCoord slotTile = TileCoord.FromPosition(point);
            PathResult result = navigation.Pathfinder.FindPath(entity.MovementIndex, tile, slotTile, known);
            if (result.Found)
            {
                entity.ReplacePath(MoveOrderPlanner.ToArray(result.Waypoints));
                entity.AssignSlot(slot, MoveOrderPlanner.FinalPoint(point, slotTile, result.Goal));
            }
        }

        /// <summary>
        /// Je jednotka uvnitř poloměru shluku DORAZIVŠÍCH jednotek svého rozkazu
        /// (pravidlo 3.3: roste s √počtu dorazivších) s tolerancí
        /// <see cref="MovementTuning.ClusterTolerancePercent"/> + jedna rozteč
        /// (jednotka na okraji shluku má střed o rozteč dál)?
        /// </summary>
        private static bool IsInsideArrivedCluster(NavigationRuntime navigation, Entity entity)
        {
            if (entity.SlotCount == 0 || !navigation.ArrivedCounts.TryGetValue(entity.ArrivalGroupId, out int arrived))
            {
                return false;
            }

            Fix radius = (ArrivalSlots.ClusterRadius(entity.SlotSpacing, arrived) * MovementTuning.ClusterTolerancePercent / MovementTuning.HundredPercent)
                + entity.SlotSpacing;
            return Separation.RawLengthSquared(entity.Position - entity.ArrivalCenter) <= radius.Raw * radius.Raw;
        }

        /// <summary>
        /// Zástup v úzkém průchodu: zablokovala krok jednotky jdoucí jednotka
        /// STEJNÉHO rozkazu, která je před ní (ve směru chůze), a je průchod
        /// v místě jednotky úzký (napříč směrem chůze nejvýš <c>MinPassageWidth</c>
        /// dlaždic volného terénu)?
        /// </summary>
        /// <remarks>
        /// Proč: místní vyhýbání v <see cref="UnitBlocking.Clip"/> pošle
        /// zablokovanou jednotku bokem kolem překážky. Ve volném terénu je to
        /// žádoucí (dav „obtéká“), ale v chodbě široké 2 dlaždice zadní jednotky
        /// skupiny s předností obešly vlastní zastavené čelo, obsadily druhý pruh
        /// a protijdoucí skupina neměla kam uhnout – musela couvat (pravidlo B:
        /// v chodbě široké 2 se má uhnout BEZ couvání; zjištěno ladicím výpisem).
        /// Čekání v zástupu je navíc přirozené: v úzkém průchodu se nepředbíhá.
        /// <para>
        /// Vzájemné čekání: dvě jednotky vedle sebe, které míří úhlopříčně na
        /// sousední dlaždice, mají každá tu druhou „před sebou“ (kladný skalární
        /// součin se směrem chůze) a čekaly na sebe navždy (zjištěno ladicím
        /// výpisem v úkolu 3.6: dav 200 jednotek u ústí řeky). Proto se zjistí,
        /// jestli je vztah VZÁJEMNÝ (podle přibližného směru spoluhráče,
        /// <see cref="ApproximateWanted"/>) a obě jednotky stojí zablokované
        /// aspoň <see cref="MovementTuning.MutualQueueBreakTicks"/> kroků; pak čeká
        /// jen jednotka BEZ přednosti podle postupu na trase (<see cref="GroupYield.Compare"/>:
        /// větší cena cesty k cíli, při shodě vyšší EntityId – úkol 5.0 sjednotil
        /// 3.12 s předností ve skupině) a zablokování se rozsekne. Krátké
        /// vzájemné čekání se nechává – v chodbě je žádoucí (dvojice počká, než
        /// protijdoucí skupina couvne; bez prodlevy se skupiny zaklínily, test
        /// čelního střetu se stojícími spojenci).
        /// (Zkoušeno a zamítnuto: „před“ = blíž cíli – couvající jednotky
        /// podle pravidla B jdou od cíle a ve frontě by se předbíhaly; „před“ =
        /// kužel ±60° – rozbilo průchod skupiny chodbou plnou spojenců.)
        /// </para>
        /// VÝKON: dvě sondy terénem, jen když je jednotka zablokovaná spoluhráčem.
        /// </remarks>
        private static bool IsQueuedInNarrowPassage(World world, NavigationRuntime navigation, int index, Entity entity, FixVec2 wanted, List<int> blockers)
        {
            if (wanted == FixVec2.Zero)
            {
                return false;
            }

            IReadOnlyList<Entity> entities = world.Entities;
            bool queued = false;
            foreach (int blocker in blockers)
            {
                Entity other = entities[blocker];
                FixVec2 toOther = other.Position - entity.Position;
                if (!other.HasMoveTarget || other.MoveOrderId != entity.MoveOrderId
                    || FixVec2.Dot(toOther, wanted) <= Fix.Zero)
                {
                    continue;
                }

                // Zablokování: obě jednotky už dlouho stojí a i spoluhráč má tuto
                // jednotku „před sebou“ – čeká jen ta bez přednosti (DETERMINISMUS:
                // stejná úplná a antisymetrická funkce priority jako přednost ve
                // skupině, úkol 5.0 A – cena cesty, pak EntityId). Krátké vzájemné
                // čekání je v pořádku (např. než protijdoucí skupina couvne),
                // proto až po MutualQueueBreakTicks.
                bool deadlock = entity.BlockedTicks >= MovementTuning.MutualQueueBreakTicks
                    && other.BlockedTicks >= MovementTuning.MutualQueueBreakTicks
                    && FixVec2.Dot(-toOther, ApproximateWanted(world, navigation, other)) > Fix.Zero;
                if (!deadlock || GroupYield.HasQueuePriority(world, navigation, other, entity))
                {
                    queued = true;
                    break;
                }
            }

            if (!queued || navigation.IsAirLayer(entity.MovementIndex))
            {
                return false;
            }

            // Šířka průchodu napříč směrem chůze: kolik volného terénu je vlevo
            // a vpravo. Jednotka je vůči terénu bod, takže chodba široká w dává
            // součet těsně pod w – práh „MinPassageWidth + ½“ tak bere jako úzké
            // chodby široké 1 a 2, ale ne 3 (tam dav obtéká; test mezery š. 3).
            Map map = world.Map;
            Fix narrow = Fix.FromInt(map.Movement.MinPassageWidth) + Fix.FromFraction(1, 2);
            FixVec2 side = new FixVec2(-wanted.Y, wanted.X).Normalized();
            FixVec2 from = entity.Position;
            Fix left = FixVec2.Distance(from, TerrainCollision.Move(map, world.Obstacles.Tiles, entity.MovementIndex, false, from, from + (side * narrow)));
            Fix right = FixVec2.Distance(from, TerrainCollision.Move(map, world.Obstacles.Tiles, entity.MovementIndex, false, from, from - (side * narrow)));
            return left + right < narrow;
        }

        /// <summary>
        /// Přibližný směr, kterým jdoucí jednotka chce jít – jen ČTENÍ stavu
        /// (na rozdíl od <see cref="TryGetAim"/> nic nemění): směr na bod podle
        /// flow fieldu (stejný jako v řízení, včetně míření dopředu 5.0 B),
        /// na další bod cesty, nebo na cíl.
        /// </summary>
        internal static FixVec2 ApproximateWanted(World world, NavigationRuntime navigation, Entity entity)
        {
            TileCoord tile = TileCoord.FromPosition(entity.Position);
            FixVec2 aim = entity.MoveTarget;
            if (entity.MoveMode == MoveMode.FlowField && world.TryGetMoveGroup(entity.MoveGroupId, out MoveGroup? group))
            {
                int[] known = world.KnownObstacles(group.Team);
                FlowField field = navigation.GetFlowField(group, known);
                if (tile != field.Goal && field.TryGetNextTile(tile, out TileCoord next))
                {
                    aim = FlowFieldAimPoint(world, navigation, entity, field, known, tile, next);
                }
            }
            else if (entity.MoveMode == MoveMode.Path && entity.PathIndex < entity.Path.Count - 1)
            {
                aim = entity.Path[entity.PathIndex].Center;
            }

            return aim - entity.Position;
        }

        /// <summary>Je mezi jednotkami, které zablokovaly krok, nepřítel?</summary>
        private static bool IsBlockedByEnemy(World world, Entity entity, List<int> blockers)
        {
            foreach (int blocker in blockers)
            {
                if (!world.AreAllies(entity.OwnerId, world.Entities[blocker].OwnerId))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Určí bod, ke kterému jednotka v tomto kroku míří.
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu.</param>
        /// <param name="entity">Jdoucí jednotka.</param>
        /// <param name="tile">Dlaždice, na které jednotka stojí.</param>
        /// <param name="aim">Bod, kam jednotka míří.</param>
        /// <param name="isFinal">True, když je to konečný cíl (dosažení = příchod).</param>
        /// <returns>False, když jednotka nemá kudy jít.</returns>
        private static bool TryGetAim(World world, NavigationRuntime navigation, Entity entity, TileCoord tile, out FixVec2 aim, out bool isFinal)
        {
            switch (entity.MoveMode)
            {
                case MoveMode.Direct:
                    aim = entity.MoveTarget;
                    isFinal = true;
                    return true;

                case MoveMode.FlowField:
                    return TryGetFlowFieldAim(world, navigation, entity, tile, out aim, out isFinal);

                default:
                    return TryGetPathAim(world, navigation, entity, tile, out aim, out isFinal);
            }
        }

        /// <summary>
        /// Sledování flow fieldu: na každé dlaždici si jednotka přečte, kterým
        /// směrem je to k cíli, a míří na střed sousední dlaždice v tom směru.
        /// Vytlačená jednotka nic nepřepočítává – na nové dlaždici má prostě nový směr.
        /// </summary>
        private static bool TryGetFlowFieldAim(World world, NavigationRuntime navigation, Entity entity, TileCoord tile, out FixVec2 aim, out bool isFinal)
        {
            if (!world.TryGetMoveGroup(entity.MoveGroupId, out MoveGroup? group))
            {
                // Skupina se maže, až ji nikdo nepoužívá – tohle je chyba v kódu.
                throw new System.InvalidOperationException("Jednotka " + entity.Id + " odkazuje na neexistující skupinu " + entity.MoveGroupId + ".");
            }

            int[] known = world.KnownObstacles(group.Team);
            FlowField field = navigation.GetFlowField(group, known);
            isFinal = false;

            // Fáze 1 (pravidlo 3.6): po poli ke společnému cíli. Cílové místo
            // jednotka dostane v okruhu příchodu (TryTakeSlot) a přejde na A*.
            if (tile != field.Goal && field.TryGetNextTile(tile, out TileCoord next))
            {
                aim = FlowFieldAimPoint(world, navigation, entity, field, known, tile, next);
                return true;
            }

            // Záložní A* ke společnému cíli, když dlaždice nemá v poli cestu
            // (jednotku sem někdo vytlačil).
            TileCoord targetTile = TileCoord.FromPosition(entity.MoveTarget);
            PathResult result = navigation.Pathfinder.FindPath(entity.MovementIndex, tile, targetTile, known);
            if (!result.Found)
            {
                aim = entity.Position;
                return false;
            }

            entity.ReplacePath(MoveOrderPlanner.ToArray(result.Waypoints));
            if (result.Goal != targetTile)
            {
                // Cíl mezitím zakryl objekt, o kterém tým ví – náhradní cíl.
                entity.SetMoveTarget(result.Goal.Center);
            }

            return TryGetPathAim(world, navigation, entity, tile, out aim, out isFinal);
        }

        /// <summary>
        /// Bod, na který jednotka na flow fieldu míří: s mířením dopředu
        /// (úkol 5.0 B, <see cref="TryGetLookaheadAim"/>), jinak střed sousední
        /// dlaždice ve směru pole (chování před úkolem 5.0).
        /// </summary>
        private static FixVec2 FlowFieldAimPoint(World world, NavigationRuntime navigation, Entity entity, FlowField field, int[] known, TileCoord tile, TileCoord next)
        {
            return TryGetLookaheadAim(world, navigation, entity, field, known, tile, out FixVec2 ahead) ? ahead : next.Center;
        }

        /// <summary>
        /// Úkol 5.0 B – míření podle směru flow fieldu: bod ve vzdálenosti
        /// <see cref="Data.MovementRules.SteerLookahead"/> od SKUTEČNÉ pozice
        /// jednotky ve směru pole interpolovaném z okolních dlaždic.
        /// </summary>
        /// <returns>False, když míření dopředu nejde použít (vypnuté, bez směru, žádná volná přímka).</returns>
        /// <remarks>
        /// <para>
        /// Proč: se středem sousední dlaždice jako cílem se v ohybu trasy
        /// sousedních jednotek SBÍHAJÍ – obě míří na tentýž bod a srazí se
        /// (původní chyba v esíčku mapy Brody). Bod před jednotkou ve směru
        /// pole trasy rovnoběžně posune: každá jednotka jde „svou stopou“.
        /// </para>
        /// <para>
        /// Interpolace (bilineární): pozice leží mezi středy čtyř dlaždic;
        /// jejich směry (jednotkové vektory k další dlaždici) se sečtou
        /// s vahami podle vzdálenosti od středů a výsledek se normalizuje.
        /// Dlaždice bez směru (cíl, neprůchozí, mimo pole) se vynechají.
        /// Na hraně mezi dlaždicemi se směr mění plynule, ne skokem.
        /// </para>
        /// <para>
        /// Míření dopředu platí jen tam, kde se pole OHÝBÁ (některá z okolních
        /// dlaždic má směr odlišný aspoň o 90°, <see cref="IsSharpTurn"/>) U ZMĚNY
        /// TERÉNU (<see cref="IsNearTerrainChange"/>) a jen pro jednotku, která se
        /// v minulém kroku nepřiblížila k cíli (<see cref="Entity.BlockedTicks"/> &gt; 0).
        /// Ohyb trasy vždy způsobí terén: neprůchozí dlaždice (skála, les, budova)
        /// nebo hranice dražšího terénu (brod v mělké vodě na mapě Brody, kde chyba
        /// vznikla). Na volné ploše se směry 90° od sebe objeví taky – při šikmé
        /// trase pole střídá V a J (stejná cena obou cest), u cíle se směry sbíhají
        /// ze všech stran –, ale trasy se tam o roh nekříží (test volné plochy). Jinde
        /// (rovná chodba, přímá nebo šikmá trasa) jednotka míří na střed sousední
        /// dlaždice jako dřív – míření dopředu by tam nic nezlepšilo, jen by
        /// zrušilo vystřeďování do pruhů (test chodby plné spojenců) a změnilo
        /// průběh hustého davu (test hustoty).
        /// </para>
        /// <para>
        /// Bod se použije, jen když k němu vede volná přímka bez řezání rohů
        /// podle ZNALOSTI týmu (stejné pravidlo rohů jako krok cesty a vyhlazení
        /// 2.10: <see cref="TerrainCollision.Move"/> vrátí přesně cílový bod)
        /// a leží na dlaždici, která je k cíli aspoň tak blízko jako ta současná
        /// (míření nesmí vést zpátky). Jinak se vzdálenost půlí; pod ½ dlaždice
        /// se použije střed sousední dlaždice.
        /// </para>
        /// DETERMINISMUS: jen celočíselná aritmetika Fix (normalizace přes
        /// <see cref="Fix.Sqrt"/>), dlaždice v pevném pořadí.
        /// </remarks>
        private static bool TryGetLookaheadAim(World world, NavigationRuntime navigation, Entity entity, FlowField field, int[] known, TileCoord tile, out FixVec2 aim)
        {
            aim = FixVec2.Zero;
            Fix lookahead = world.Map.Movement.SteerLookahead;
            if (lookahead <= Fix.Zero || navigation.IsAirLayer(entity.MovementIndex) || entity.BlockedTicks == 0)
            {
                return false;
            }

            FixVec2 direction = InterpolatedFieldDirection(field, entity.Position, field.GetDirection(tile), out bool bends);
            if (!bends || direction == FixVec2.Zero || !IsNearTerrainChange(world.Map, known, entity.MovementIndex, tile))
            {
                // Pole se kolem jednotky neohýbá (rovná chodba, přímá či šikmá trasa),
                // nebo se ohýbá bez změny terénu (na volné ploše se při šikmé trase
                // střídají směry V a J, u cíle se sbíhají ze všech stran): míření dopředu by jen zrušilo vystřeďování do
                // pruhů dlaždic a změnilo chování, které funguje (zjištěno testy
                // chodby plné spojenců a volné plochy) – platí střed sousední
                // dlaždice jako dřív.
                return false;
            }

            long tileCost = field.GetCost(tile);
            Map map = world.Map;
            for (Fix distance = lookahead; distance >= MinLookahead; distance /= 2)
            {
                FixVec2 candidate = entity.Position + (direction * distance);
                if (!map.IsInside(candidate))
                {
                    continue;
                }

                long candidateCost = field.GetCost(TileCoord.FromPosition(candidate));
                if (candidateCost <= tileCost
                    && TerrainCollision.Move(map, known, entity.MovementIndex, false, entity.Position, candidate) == candidate)
                {
                    aim = candidate;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Mění se v okolí 3 × 3 dlaždice <paramref name="tile"/> terén – je tam
        /// neprůchozí dlaždice (terén, okraj mapy, známá budova či ložisko podle
        /// znalosti týmu), nebo dlaždice s jinou rychlostí pohybu (mělká voda)?
        /// </summary>
        /// <remarks>Okraj mapy se počítá jako překážka – trasa se o něj láme stejně jako o skálu.</remarks>
        private static bool IsNearTerrainChange(Map map, int[] known, int movementIndex, TileCoord tile)
        {
            int ownPercent = map.GetSpeedPercent(movementIndex, tile.X, tile.Y);
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = tile.X + dx;
                    int y = tile.Y + dy;
                    if (!map.IsInside(x, y)
                        || !TerrainCollision.IsOpen(map, known, movementIndex, x, y)
                        || map.GetSpeedPercent(movementIndex, x, y) != ownPercent)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Je mezi dvěma směry mřížky ohyb aspoň 90°? Skalární součin
        /// celočíselných vektorů (dx, dy) ≤ 0 ⇔ úhel ≥ 90°. Směr „žádný“ ohyb není.
        /// </summary>
        /// <remarks>
        /// Proč až 90°: rozdíl 45° (E vedle NE) vzniká všude, kde pole vede
        /// šikmo nebo kde se pruhy chodby sbíhají k cíli – to je „rovná“ trasa,
        /// kterou míření na střed dlaždice zvládá. S prahem 45° se míření dopředu
        /// zapínalo na volné ploše skoro všude a změnilo chování chodeb
        /// a hustého davu, kde nic nezlepšilo (zjištěno testy chodby a hustoty).
        /// </remarks>
        private static bool IsSharpTurn(byte a, byte b)
        {
            if (a == GridDirections.None || b == GridDirections.None)
            {
                return false;
            }

            int dot = (GridDirections.Dx(a) * GridDirections.Dx(b)) + (GridDirections.Dy(a) * GridDirections.Dy(b));
            return dot <= 0;
        }

        /// <summary>
        /// Směr flow fieldu v bodě <paramref name="position"/> – bilineární
        /// interpolace směrů čtyř dlaždic, mezi jejichž středy bod leží
        /// (viz <see cref="TryGetLookaheadAim"/>). Nulový vektor, když žádná
        /// z nich směr nemá nebo se směry vyruší.
        /// </summary>
        /// <param name="field">Flow field.</param>
        /// <param name="position">Bod (skutečná pozice jednotky).</param>
        /// <param name="ownDirection">Směr dlaždice, na které jednotka stojí.</param>
        /// <param name="bends">True, když se směr některé z dlaždic liší od <paramref name="ownDirection"/> aspoň o 90° (pole se tu ohýbá, <see cref="IsSharpTurn"/>).</param>
        private static FixVec2 InterpolatedFieldDirection(FlowField field, FixVec2 position, byte ownDirection, out bool bends)
        {
            bends = false;
            // Souřadnice vůči středům dlaždic: střed dlaždice x leží na x + ½.
            long px = position.X.Raw - (Fix.Scale / 2);
            long py = position.Y.Raw - (Fix.Scale / 2);

            // DETERMINISMUS: dělení se zaokrouhlením dolů i pro záporná čísla
            // (bod u levého / horního okraje mapy) – celočíselné dělení v C#
            // zaokrouhluje k nule, posun o 10 bitů (>>) zaokrouhluje dolů.
            int baseX = (int)(px >> Fix.FractionBits);
            int baseY = (int)(py >> Fix.FractionBits);
            long fracX = px - ((long)baseX << Fix.FractionBits);
            long fracY = py - ((long)baseY << Fix.FractionBits);

            long sumX = 0;
            long sumY = 0;
            for (int dy = 0; dy <= 1; dy++)
            {
                for (int dx = 0; dx <= 1; dx++)
                {
                    long weightX = dx == 0 ? Fix.Scale - fracX : fracX;
                    long weightY = dy == 0 ? Fix.Scale - fracY : fracY;
                    long weight = weightX * weightY;
                    byte dir = field.GetDirection(new TileCoord(baseX + dx, baseY + dy));
                    if (weight == 0 || dir == GridDirections.None)
                    {
                        continue;
                    }

                    bends |= IsSharpTurn(ownDirection, dir);
                    FixVec2 unit = new FixVec2(Fix.FromInt(GridDirections.Dx(dir)), Fix.FromInt(GridDirections.Dy(dir))).Normalized();
                    sumX += unit.X.Raw * weight;
                    sumY += unit.Y.Raw * weight;
                }
            }

            // Váhy jsou v jednotkách Scale² – zpět na Fix (směr se stejně normalizuje).
            var sum = new FixVec2(Fix.FromRaw(sumX >> Fix.FractionBits), Fix.FromRaw(sumY >> Fix.FractionBits));
            return sum == FixVec2.Zero ? FixVec2.Zero : sum.Normalized();
        }

        /// <summary>
        /// Sledování vlastní cesty z A*.
        /// </summary>
        /// <remarks>
        /// Princip:
        /// 1) Stojí-li jednotka na některém z příštích <see cref="MovementTuning.PathLookahead"/>
        ///    bodů cesty, posune ukazatel ZA něj – bod je splněný, jakmile do jeho
        ///    dlaždice vstoupí (nemusí dojít až na střed – zatáčky jsou plynulejší).
        /// 2) Míří na další bod (střed dlaždice), u posledního bodu na přesný cíl.
        /// 3) Není-li současná dlaždice s cílovým bodem krokově sousední (jednotku
        ///    někdo odstrčil), cesta se přepočítá z místa, kde jednotka je.
        ///    Přímka k nesousední dlaždici by mohla vést přes skálu.
        /// Krokovou sousednost posuzuje podle ZNALOSTI týmu, stejně jako
        /// plánování: o překážce, kterou tým nezná, jednotka neví – zastaví ji
        /// až skutečná kolize, a než k ní dojde, překážku uvidí (dohled je
        /// větší než kolizní poloměr) a cestu přeplánuje.
        /// </remarks>
        private static bool TryGetPathAim(World world, NavigationRuntime navigation, Entity entity, TileCoord tile, out FixVec2 aim, out bool isFinal)
        {
            Map map = world.Map;
            int[] known = world.KnownObstacles(world.TeamOf(entity.OwnerId));
            IReadOnlyList<TileCoord> path = entity.Path;
            int index = entity.PathIndex;
            int lookaheadEnd = System.Math.Min(path.Count, index + MovementTuning.PathLookahead);
            for (int j = index; j < lookaheadEnd; j++)
            {
                if (path[j] == tile)
                {
                    index = j + 1;
                    break;
                }
            }

            // Zkratka: jde-li z dlaždice jednotky přímo krokovat až na NÁSLEDUJÍCÍ
            // bod, aktuální se přeskočí. Bez toho mířilo několik jednotek jednoho
            // rozkazu (fáze 1 – stejný cíl, stejné body cesty) ze sousedních
            // dlaždic na střed téže dlaždice a zaklínily se o sebe napořád
            // (zjištěno ladicím výpisem, test záložního A* u flow fieldu).
            if (index + 1 < path.Count && path[index] != tile
                && TerrainCollision.CanStep(map, known, entity.MovementIndex, tile, path[index + 1]))
            {
                index++;
            }

            entity.SetPathIndex(index);
            TileCoord goalTile = path[path.Count - 1];
            TileCoord aimTile = index < path.Count ? path[index] : goalTile;

            if (aimTile != tile && !TerrainCollision.CanStep(map, known, entity.MovementIndex, tile, aimTile))
            {
                // Vytlačení z cesty → nová cesta ze současné dlaždice. Jednotka
                // je pořád ve stejné oblasti dosažitelnosti (kolize s terénem ji
                // nepustí přes roh ani do skály), takže cesta k cíli existuje.
                PathResult result = navigation.Pathfinder.FindPath(entity.MovementIndex, tile, goalTile, known);
                if (!result.Found)
                {
                    aim = entity.Position;
                    isFinal = false;
                    return false;
                }

                entity.ReplacePath(MoveOrderPlanner.ToArray(result.Waypoints));
                path = entity.Path;
                aimTile = entity.PathIndex < path.Count ? path[entity.PathIndex] : goalTile;
            }

            isFinal = aimTile == goalTile;
            aim = isFinal ? entity.MoveTarget : aimTile.Center;
            return true;
        }

        /// <summary>
        /// Pojistka příchodu: dotýká se jednotka spoluhráče ze stejného rozkazu,
        /// který už dorazil? Čte jen pozice a stav ze začátku kroku.
        /// </summary>
        /// <param name="entities">Entity světa.</param>
        /// <param name="navigation">Odvozená data pohybu.</param>
        /// <param name="index">Index jednotky.</param>
        /// <param name="entity">Jednotka.</param>
        /// <param name="maxRadius">Největší poloměr kolize.</param>
        private static bool TouchesArrivedOrderMate(IReadOnlyList<Entity> entities, NavigationRuntime navigation, int index, Entity entity, Fix maxRadius)
        {
            int order = entity.ArrivalGroupId;
            if (order == 0 || !navigation.ArrivedCounts.ContainsKey(order))
            {
                return false;
            }

            FixVec2[] positions = navigation.Positions;

            int[] arrivedOrders = navigation.ArrivedOrders;
            bool selfAir = navigation.IsAirLayer(entity.MovementIndex);
            Fix slack = MovementTuning.ArrivalContactSlack;
            FixVec2 position = positions[index];

            navigation.Grid.GetCellRange(position, entity.CollisionRadius + maxRadius + slack, out int minX, out int minY, out int maxX, out int maxY);
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    foreach (int other in navigation.Grid.GetCell(cx, cy))
                    {
                        if (other == index || arrivedOrders[other] != order)
                        {
                            continue;
                        }

                        Entity mate = entities[other];
                        if (navigation.IsAirLayer(mate.MovementIndex) != selfAir)
                        {
                            continue;
                        }

                        Fix contact = entity.CollisionRadius + mate.CollisionRadius + slack;
                        if (Separation.RawLengthSquared(position - positions[other]) <= contact.Raw * contact.Raw)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }
    }
}
