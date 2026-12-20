using System.Collections.Generic;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Movement;

namespace Rts.Sim.Systems
{
    /// <summary>
    /// Stavba budov stavitelem (úkol 4.3) v postupu ze zadání:
    /// 1) kontrola místa při zadání příkazu (<see cref="Commands.BuildCommand"/>),
    /// 2) stavitel jde na místo – suroviny se zatím neodečítají,
    /// 3) u plochy znovu kontrola místa, nepřítele a surovin,
    /// 4) suroviny se odečtou a stavba začne (průběh v čase).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Kdo staví (rozhodnutí 4.3):</b> stavba postupuje, jen když u ní stojí
    /// stavitel. Stavitel, který odejde, stavbu zastaví; dokončit ji může
    /// kterýkoli vlastní stavitel (<see cref="Commands.ContinueBuildCommand"/>).
    /// </para>
    /// <para>
    /// <b>Víc stavitelů – klesající přínos (úkol 4.5).</b> Na stavbě pracuje
    /// nejvýš <see cref="World.MaxBuildersPerSite"/> stavitelů (5, z dat); k-tý
    /// z nich přidá 1/k „kroku práce“ (harmonická řada). Aby nebylo potřeba
    /// zaokrouhlovat, počítá se práce v jednotkách 1/60 kroku
    /// (<see cref="WorkUnitsPerTick"/>): 60 je nejmenší společný násobek čísel
    /// 1–5, takže přínosy 60 / 30 / 20 / 15 / 12 jsou celá čísla. Stavba je hotová
    /// při <c>build_time</c> × 60. Přínos závisí JEN na počtu stavitelů – kdo je
    /// „první“, nehraje roli (součet je pro stejný počet vždy stejný).
    /// </para>
    /// <para>
    /// <b>Místa a čekání.</b> Místo na stavbě drží stavitel ve fázi
    /// <see cref="ConstructPhase.Building"/> – i když ho na chvíli odsunul
    /// spojenec. Kdo přijde k plné stavbě, čeká u ní (<see cref="ConstructPhase.Waiting"/>,
    /// stojící jednotka). Na konci kroku se volná místa obsadí NEJBLIŽŠÍMI
    /// čekajícími (vzdálenost ke středu budovy, shodu rozhoduje nižší
    /// <c>EntityId</c>). Místa se neukládají zvlášť, odvozují se z fází
    /// stavitelů (jeden zdroj pravdy – jako rezervace u ložisek).
    /// </para>
    /// <para>
    /// <b>Základy a vyklizení plochy.</b> Po zahájení vzniknou základy
    /// (<see cref="BuildingState.Foundation"/>), které ještě neblokují pohyb.
    /// Vlastní a spojenecké jednotky stojící na ploše dostanou rozkaz odejít na
    /// nejbližší volné místo – tam je i jejich nové stanoviště, do budovy se
    /// nevracejí. Jakmile je plocha prázdná, budova se zapíše do překážek
    /// a stavba běží. Proč ne hned: jednotka uvnitř překážky by v ní uvízla.
    /// </para>
    /// <para>
    /// Stavitel chodí stejně jako při těžbě – vydá si rozkaz k pohybu a čeká,
    /// až zastaví. Stavějící stavitel STOJÍ, takže uhýbá procházejícím
    /// spojencům a po návratu pokračuje (úkol 3.4).
    /// </para>
    /// <para>
    /// DETERMINISMUS: stavitelé i budovy v pořadí ID, pracovní dlaždice
    /// v pevném pořadí, výběr čekajícího podle vzdálenosti a pak ID, vše
    /// celočíselně (žádné zlomky – proto jednotky 1/60).
    /// </para>
    /// </remarks>
    public static class ConstructionSystem
    {
        /// <summary>Kolikrát po sobě smí stavitel nedojít na místo, než úkol vzdá (jako u těžby).</summary>
        public const int MaxRetries = 3;

        /// <summary>
        /// Jednotek práce v jednom „kroku práce“ (práce jednoho stavitele za krok).
        /// 60 = nejmenší společný násobek 1, 2, 3, 4, 5 (i 6), takže přínos k-tého
        /// stavitele 60 / k je vždy celé číslo. Proto je
        /// <see cref="Data.DataLimits.MaxBuildersPerSite"/> nejvýš 6.
        /// </summary>
        public const int WorkUnitsPerTick = 60;

        /// <summary>
        /// Kolik procent zaplacené ceny vrátí zrušení rozestavěné budovy
        /// (CLAUDE.md, „Zrušení rozestavěné budovy“: fixně 50 %, zaokrouhleno dolů).
        /// </summary>
        public const int CancelRefundPercent = 50;

        /// <summary>
        /// Jeden krok stavby: stavitelé (cesta, zahájení, práce, čekání) a pak
        /// budovy (vyklizení plochy, obsazení volných míst čekajícími, přičtení
        /// práce, dokončení).
        /// </summary>
        public static void Step(World world)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            for (int i = 0; i < entities.Count; i++)
            {
                Entity entity = entities[i];
                Constructor? constructor = entity.Constructor;
                if (constructor == null || constructor.Phase == ConstructPhase.Idle)
                {
                    continue;
                }

                switch (constructor.Phase)
                {
                    case ConstructPhase.ToSite:
                        StepToSite(world, entity, constructor);
                        break;
                    case ConstructPhase.Building:
                        StepBuilding(world, entity, constructor);
                        break;
                    case ConstructPhase.Waiting:
                        StepWaiting(world, entity, constructor);
                        break;
                }

                CountAtSite(world, constructor);
            }

            // Budovy: zahájení stavby výše jen přidává na konec seznamu, pořadí ID platí.
            IReadOnlyList<Building> buildings = world.Buildings;
            for (int i = 0; i < buildings.Count; i++)
            {
                Building building = buildings[i];
                if (building.State == BuildingState.Foundation)
                {
                    TryClearPlot(world, building);
                }

                FillFreeSlots(world, building);
                if (building.State == BuildingState.UnderConstruction)
                {
                    // Práce se přičítá najednou za všechny stavitele – přínos závisí
                    // jen na jejich POČTU, ne na pořadí (úkol 4.5).
                    building.BuildProgress = System.Math.Min(building.RequiredWork, building.BuildProgress + WorkPerTick(building.WorkersThisTick, world.MaxBuildersPerSite));
                    if (building.BuildProgress >= building.RequiredWork)
                    {
                        building.State = BuildingState.Complete;
                        world.Notify(building.OwnerId, NotificationKind.BuildCompleted, BuildProblem.None, "Stavba dokončena: " + building.Type.Name + ".");
                    }
                }

                // Pomocná počitadla nejsou stav – mezi kroky musí být vždy nulová.
                building.SlotHoldersThisTick = 0;
                building.WaitersThisTick = 0;
                building.WorkersThisTick = 0;
            }
        }

        /// <summary>
        /// Práce, kterou za jeden krok odvede <paramref name="builders"/> stavitelů
        /// (v jednotkách 1/60 kroku): 60 + 30 + 20 + 15 + 12… = Σ 60 / k pro
        /// k = 1 … min(<paramref name="builders"/>, <paramref name="maxBuilders"/>).
        /// </summary>
        /// <remarks>
        /// Příklad: 1 → 60, 2 → 90, 3 → 110, 4 → 125, 5 → 137 (5 stavitelů
        /// ≈ 2,28× rychleji než jeden). Dělení je vždy beze zbytku
        /// (<see cref="WorkUnitsPerTick"/>), takže se nic nezaokrouhluje.
        /// </remarks>
        public static int WorkPerTick(int builders, int maxBuilders)
        {
            int count = System.Math.Min(builders, maxBuilders);
            int work = 0;
            for (int k = 1; k <= count; k++)
            {
                work += WorkUnitsPerTick / k;
            }

            return work;
        }

        /// <summary>
        /// Stavba zmizela (zničena – <see cref="World.DestroyBuilding"/>, nebo
        /// zrušena – <see cref="Cancel"/>): všichni stavitelé, kteří na ní
        /// pracovali, čekali u ní nebo k ní šli, přestanou a zůstanou stát na
        /// místě bez úkolu (rozhodnuto 12/2026).
        /// </summary>
        internal static void ReleaseBuilders(World world, Building site)
        {
            foreach (Entity entity in world.Entities)
            {
                Constructor? constructor = entity.Constructor;
                if (constructor != null && constructor.Phase != ConstructPhase.Idle && IsHeadingTo(entity, constructor, site))
                {
                    constructor.ClearTask();
                    entity.Stop();
                }
            }
        }

        /// <summary>
        /// Najde vlastní NEDOKONČENOU stavbu hráče <paramref name="playerId"/> typu
        /// <paramref name="buildingTypeId"/> s rohem <paramref name="origin"/>, nebo null.
        /// </summary>
        public static Building? FindOwnSite(World world, int playerId, string buildingTypeId, TileCoord origin)
        {
            foreach (Building building in world.Buildings)
            {
                if (building.OwnerId == playerId && !building.IsComplete && building.Origin == origin && building.Type.Id == buildingTypeId)
                {
                    return building;
                }
            }

            return null;
        }

        /// <summary>True, pokud nějaký vlastní stavitel jde na plánovanou (ještě nezahájenou) stavbu.</summary>
        public static bool HasPlannedSite(World world, int playerId, string buildingTypeId, TileCoord origin)
        {
            foreach (Entity entity in world.Entities)
            {
                if (IsPlanned(entity, playerId, buildingTypeId, origin))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Zrušení stavby (<see cref="Commands.CancelBuildCommand"/>). Je-li stavba
        /// zahájená (základy nebo rozestavěná budova – suroviny už byly odečtené),
        /// vrátí se <see cref="CancelRefundPercent"/> % ZAPLACENÉ ceny každé
        /// suroviny zaokrouhleno dolů, budova zmizí a stavitelé zůstanou stát.
        /// Není-li ještě zahájená (stavitelé jdou na místo), jde jen o zrušení
        /// příkazu – stavitelé zastaví a nic se nevrací, protože nic nebylo odečteno.
        /// </summary>
        internal static void Cancel(World world, int playerId, string buildingTypeId, TileCoord origin)
        {
            Building? site = FindOwnSite(world, playerId, buildingTypeId, origin);
            if (site != null)
            {
                world.GetResources(playerId).Refund(CostRecord.Percent(site.PaidCost, CancelRefundPercent));
                ReleaseBuilders(world, site);
                world.RemoveBuilding(site.Id);
                return;
            }

            foreach (Entity entity in world.Entities)
            {
                if (IsPlanned(entity, playerId, buildingTypeId, origin))
                {
                    entity.Constructor!.ClearTask();
                    entity.Stop();
                }
            }
        }

        /// <summary>
        /// Příkaz ke stavbě: stavitelé, kteří budovu umí postavit (seřazení podle
        /// ID), jdou na místo. Těžbu ruší; náklad si nechávají.
        /// </summary>
        internal static void AssignNew(World world, IReadOnlyList<Entity> builders, BuildingDef type, TileCoord origin)
        {
            foreach (Entity entity in builders)
            {
                Constructor constructor = entity.Constructor!;
                entity.Gatherer?.ClearTask();
                entity.Combatant?.ClearOrder();
                entity.Follow = null;
                constructor.ClearTask();
                constructor.Phase = ConstructPhase.ToSite;
                constructor.BuildingTypeId = type.Id;
                constructor.SiteOrigin = origin;
                GoToWorkTile(world, entity, constructor, type);
            }
        }

        /// <summary>Příkaz pokračovat ve stavbě: stavitelé jdou k rozestavěné budově <paramref name="site"/>.</summary>
        internal static void AssignContinue(World world, IReadOnlyList<Entity> builders, Building site)
        {
            foreach (Entity entity in builders)
            {
                Constructor constructor = entity.Constructor!;
                entity.Gatherer?.ClearTask();
                entity.Combatant?.ClearOrder();
                entity.Follow = null;
                constructor.ClearTask();
                constructor.Phase = ConstructPhase.ToSite;
                constructor.BuildingTypeId = site.Type.Id;
                constructor.SiteOrigin = site.Origin;
                constructor.SiteId = site.Id;
                GoToWorkTile(world, entity, constructor, site.Type);
            }
        }

        /// <summary>
        /// Cesta na místo. Po příchodu na dlaždici u plochy: zahájená stavba →
        /// přidat se; jinak kontrola kroku 3 a zahájení, nebo hláška
        /// „Stavba nebyla zahájena“ a stavitel zůstane stát.
        /// </summary>
        private static void StepToSite(World world, Entity entity, Constructor constructor)
        {
            if (entity.HasMoveTarget || entity.HasHome)
            {
                return;
            }

            BuildingDef type = world.Map.FindBuildingType(constructor.BuildingTypeId)!;
            if (!IsAdjacent(TileCoord.FromPosition(entity.Position), constructor.SiteOrigin, type.Width, type.Height))
            {
                if (CountRetry(constructor))
                {
                    GoToWorkTile(world, entity, constructor, type);
                }

                return;
            }

            Building? site = FindSite(world, entity, constructor);
            if (site != null)
            {
                if (site.IsComplete)
                {
                    constructor.ClearTask();
                    return;
                }

                constructor.SiteId = site.Id;
                constructor.Retries = 0;

                // Volné místo bez čekajících → rovnou stavět. Čekají-li už jiní,
                // přidá se k nim: volné místo na konci kroku dostane NEJBLIŽŠÍ
                // čekající (pravidlo úkolu 4.5), ne ten, kdo zrovna přišel.
                CountSite(world, site, entity, out int holders, out int waiters);
                if (holders < world.MaxBuildersPerSite && waiters == 0)
                {
                    constructor.Phase = ConstructPhase.Building;
                    StepBuilding(world, entity, constructor);
                }
                else
                {
                    constructor.Phase = ConstructPhase.Waiting;
                }

                return;
            }

            if (constructor.SiteId.IsValid)
            {
                // Pokračování ve stavbě, která mezitím zmizela.
                constructor.ClearTask();
                return;
            }

            // Krok 3: kontrola podle skutečnosti.
            BuildProblem problem = BuildPlacement.CheckStart(world, entity.OwnerId, type, constructor.SiteOrigin);
            if (problem != BuildProblem.None)
            {
                world.Notify(entity.OwnerId, NotificationKind.BuildNotStarted, problem, "Stavba nebyla zahájena: " + BuildProblemText.Describe(problem));
                constructor.ClearTask();
                return;
            }

            // Krok 4: odečíst přesně cenu a založit stavbu; budova si zaplacenou
            // částku uloží (zrušení vrací 50 % z ní, úkol 4.5).
            world.GetResources(entity.OwnerId).Spend(type.Cost);
            Building started = world.StartConstruction(entity.OwnerId, type, constructor.SiteOrigin, type.Cost);
            constructor.Phase = ConstructPhase.Building;
            constructor.SiteId = started.Id;
            constructor.Retries = 0;

            // Ostatní stavitelé téhož plánu (stejný příkaz) se ke stavbě vážou hned:
            // zrušení či zničení stavby je pak zastaví a nezaloží novou stavbu.
            foreach (Entity other in world.Entities)
            {
                if (other != entity && IsPlanned(other, entity.OwnerId, type.Id, constructor.SiteOrigin))
                {
                    other.Constructor!.SiteId = started.Id;
                }
            }
        }

        /// <summary>
        /// Stavění: stojí-li stavitel u stavby, která už blokuje plochu, započítá
        /// se mezi pracující tohoto kroku (práci přičte budova najednou, viz
        /// <see cref="WorkPerTick"/>). Hotová nebo zmizelá stavba → konec.
        /// Odsunutý stavitel místo na stavbě DRŽÍ: vrací se na stanoviště, nebo
        /// si zvolí jinou dlaždici u plochy (nejvýš <see cref="MaxRetries"/>×).
        /// </summary>
        private static void StepBuilding(World world, Entity entity, Constructor constructor)
        {
            if (!TryGetOwnSite(world, entity, constructor, out Building? site))
            {
                constructor.ClearTask();
                return;
            }

            if (!StayAtSite(world, entity, constructor, site))
            {
                return;
            }

            if (site.State == BuildingState.UnderConstruction)
            {
                site.WorkersThisTick++;
            }
        }

        /// <summary>
        /// Čekání u plné stavby (úkol 4.5): stavitel stojí u ní (uhýbá spojencům
        /// jako každá stojící jednotka). Místo mu přidělí <see cref="FillFreeSlots"/>.
        /// Hotová nebo zmizelá stavba → konec čekání.
        /// </summary>
        private static void StepWaiting(World world, Entity entity, Constructor constructor)
        {
            if (!TryGetOwnSite(world, entity, constructor, out Building? site))
            {
                constructor.ClearTask();
                return;
            }

            StayAtSite(world, entity, constructor, site);
        }

        /// <summary>
        /// Drží stavitele u stavby: jde-li nebo se vrací na stanoviště, čeká se;
        /// stojí-li jinde (odsunul ho přicházející spojenec), jde zpět na dlaždici
        /// u plochy – po <see cref="MaxRetries"/> neúspěších úkol vzdá.
        /// </summary>
        /// <returns>True, pokud stavitel stojí u plochy.</returns>
        private static bool StayAtSite(World world, Entity entity, Constructor constructor, Building site)
        {
            if (entity.HasMoveTarget)
            {
                return false;
            }

            if (!IsAdjacent(TileCoord.FromPosition(entity.Position), site.Origin, site.Width, site.Height))
            {
                if (!entity.HasHome && CountRetry(constructor))
                {
                    GoToWorkTile(world, entity, constructor, site.Type);
                }

                return false;
            }

            constructor.Retries = 0;
            return true;
        }

        /// <summary>Vlastní nedokončená stavba stavitele (podle <see cref="Constructor.SiteId"/>).</summary>
        private static bool TryGetOwnSite(World world, Entity entity, Constructor constructor, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Building? site)
        {
            return world.TryGetBuilding(constructor.SiteId, out site) && !site.IsComplete && site.OwnerId == entity.OwnerId;
        }

        /// <summary>
        /// Započítá stavitele u jeho stavby do pomocných počitadel kroku: drží místo
        /// (<see cref="ConstructPhase.Building"/>), nebo čeká (<see cref="ConstructPhase.Waiting"/>).
        /// </summary>
        private static void CountAtSite(World world, Constructor constructor)
        {
            if (!constructor.IsAtSite || !world.TryGetBuilding(constructor.SiteId, out Building? site))
            {
                return;
            }

            if (constructor.Phase == ConstructPhase.Building)
            {
                site.SlotHoldersThisTick++;
            }
            else
            {
                site.WaitersThisTick++;
            }
        }

        /// <summary>
        /// Spočítá stavitele stavby <paramref name="site"/> (kromě <paramref name="self"/>):
        /// kolik drží místo a kolik čeká. Prochází všechny entity – volá se jen
        /// při příchodu stavitele ke stavbě, ne každý krok.
        /// </summary>
        private static void CountSite(World world, Building site, Entity self, out int holders, out int waiters)
        {
            holders = 0;
            waiters = 0;
            foreach (Entity other in world.Entities)
            {
                Constructor? c = other.Constructor;
                if (other == self || c == null || c.SiteId != site.Id)
                {
                    continue;
                }

                if (c.Phase == ConstructPhase.Building)
                {
                    holders++;
                }
                else if (c.Phase == ConstructPhase.Waiting)
                {
                    waiters++;
                }
            }
        }

        /// <summary>
        /// Volná místa na stavbě obsadí čekající stavitelé – vždy ten NEJBLIŽŠÍ
        /// ke středu budovy; shodu vzdáleností rozhoduje nižší <c>EntityId</c>
        /// (úkol 4.5). Nastoupivší staví od příštího kroku.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: entity se procházejí v pořadí ID a nahrazuje se jen
        /// OSTŘE bližší – při shodě vyhraje dřív nalezený, tedy nižší ID.
        /// Vzdálenost je druhá mocnina v surových jednotkách fixed-pointu (long).
        /// </remarks>
        private static void FillFreeSlots(World world, Building site)
        {
            int free = world.MaxBuildersPerSite - site.SlotHoldersThisTick;
            int waiting = site.WaitersThisTick;
            if (site.IsComplete)
            {
                return;
            }

            // Střed obdélníku v surových jednotkách: roh + polovina rozměru.
            long centerX = ((long)site.Origin.X * Core.Fix.Scale) + ((long)site.Width * Core.Fix.Scale / 2);
            long centerY = ((long)site.Origin.Y * Core.Fix.Scale) + ((long)site.Height * Core.Fix.Scale / 2);
            while (free > 0 && waiting > 0)
            {
                Constructor? best = null;
                long bestDistance = long.MaxValue;
                foreach (Entity entity in world.Entities)
                {
                    Constructor? c = entity.Constructor;
                    if (c == null || c.Phase != ConstructPhase.Waiting || c.SiteId != site.Id)
                    {
                        continue;
                    }

                    long dx = entity.Position.X.Raw - centerX;
                    long dy = entity.Position.Y.Raw - centerY;
                    long distance = (dx * dx) + (dy * dy);
                    if (distance < bestDistance)
                    {
                        best = c;
                        bestDistance = distance;
                    }
                }

                if (best == null)
                {
                    return;
                }

                best.Phase = ConstructPhase.Building;
                best.Retries = 0;
                free--;
                waiting--;
            }
        }

        /// <summary>Patří stavitel ke stavbě <paramref name="site"/> – podle ID, nebo jako plán téhož typu na stejném místě?</summary>
        private static bool IsHeadingTo(Entity entity, Constructor constructor, Building site)
        {
            return constructor.SiteId == site.Id
                || IsPlanned(entity, site.OwnerId, site.Type.Id, site.Origin);
        }

        /// <summary>
        /// Jde stavitel hráče <paramref name="playerId"/> na plánovanou, dosud
        /// nezahájenou stavbu typu <paramref name="buildingTypeId"/> s rohem <paramref name="origin"/>?
        /// </summary>
        private static bool IsPlanned(Entity entity, int playerId, string buildingTypeId, TileCoord origin)
        {
            Constructor? c = entity.Constructor;
            return c != null && entity.OwnerId == playerId && c.Phase == ConstructPhase.ToSite && !c.SiteId.IsValid
                && c.SiteOrigin == origin && c.BuildingTypeId == buildingTypeId;
        }

        /// <summary>
        /// Základy: stojí-li na ploše nepřítel, čeká se. Vlastní a spojenecké
        /// STOJÍCÍ jednotky dostanou rozkaz odejít na nejbližší volné místo
        /// (jdoucí jednotky plochu samy opustí). Prázdná plocha → zablokovat, stavba běží.
        /// </summary>
        private static void TryClearPlot(World world, Building building)
        {
            bool occupied = false;
            foreach (Entity unit in world.Entities)
            {
                if (IsWorkingOn(unit, building) || !BuildPlacement.IsOnPlot(world, unit, building.Origin, building.Width, building.Height))
                {
                    continue;
                }

                occupied = true;
                if (!world.AreAllies(unit.OwnerId, building.OwnerId) || unit.HasMoveTarget)
                {
                    continue;
                }

                TileCoord? free = world.FindFreeTileOutside(building.Origin, building.Width, building.Height, unit.MovementIndex, unit.Position);
                if (free != null)
                {
                    MoveOrderPlanner.Issue(world, new[] { unit }, free.Value.Center);
                }
            }

            if (!occupied)
            {
                world.PlaceFoundation(building);
            }
        }

        /// <summary>
        /// Najde zahájenou stavbu stavitele: podle <see cref="Constructor.SiteId"/>,
        /// nebo vlastní budovu stejného typu na stejném místě (zahájil ji jiný
        /// stavitel z téhož příkazu – ostatní se k ní přidají).
        /// </summary>
        private static Building? FindSite(World world, Entity entity, Constructor constructor)
        {
            if (constructor.SiteId.IsValid)
            {
                return world.TryGetBuilding(constructor.SiteId, out Building? byId) && byId.OwnerId == entity.OwnerId ? byId : null;
            }

            foreach (Building building in world.Buildings)
            {
                if (building.OwnerId == entity.OwnerId && building.Origin == constructor.SiteOrigin && building.Type.Id == constructor.BuildingTypeId)
                {
                    return building;
                }
            }

            return null;
        }

        /// <summary>
        /// Je jednotka stavitelem této stavby, který u ní stojí a staví (nebo čeká
        /// na místo, úkol 4.5)? Takový
        /// plochu neblokuje – stojí na dlaždici vedle ní a jeho kruh smí do plochy
        /// mírně zasahovat (větší poloměr). Stavitel téže stavby, který přes
        /// plochu teprve jde, ji ale blokuje jako kdokoli jiný.
        /// </summary>
        private static bool IsWorkingOn(Entity unit, Building building)
        {
            Constructor? constructor = unit.Constructor;
            return constructor != null && constructor.IsAtSite && constructor.SiteId == building.Id
                && !building.Covers(TileCoord.FromPosition(unit.Position));
        }

        /// <summary>
        /// Vybere dlaždici u plochy (8-okolí): průchozí, bez známého objektu,
        /// dosažitelná, nejbližší ke staviteli; přednost mají dlaždice, které
        /// nedrží jiný stavitel téže stavby. Pak pošle stavitele na ni.
        /// </summary>
        private static void GoToWorkTile(World world, Entity entity, Constructor constructor, BuildingDef type)
        {
            var taken = new List<TileCoord>();
            foreach (Entity other in world.Entities)
            {
                Constructor? c = other.Constructor;
                if (other != entity && c != null && c.Phase != ConstructPhase.Idle
                    && c.SiteOrigin == constructor.SiteOrigin && c.BuildingTypeId == constructor.BuildingTypeId)
                {
                    taken.Add(c.WorkTile);
                }
            }

            TileCoord? tile = ChooseRingTile(world, entity, constructor.SiteOrigin, type.Width, type.Height, taken)
                ?? ChooseRingTile(world, entity, constructor.SiteOrigin, type.Width, type.Height, null);
            if (tile == null)
            {
                constructor.ClearTask();
                return;
            }

            constructor.WorkTile = tile.Value;
            if (entity.HasMoveTarget || TileCoord.FromPosition(entity.Position) != tile.Value)
            {
                MoveOrderPlanner.Issue(world, new[] { entity }, tile.Value.Center);
            }
        }

        /// <summary>Dlaždice v 8-okolí obdélníku, na kterou stavitel dojde (viz <see cref="GoToWorkTile"/>).</summary>
        private static TileCoord? ChooseRingTile(World world, Entity entity, TileCoord origin, int width, int height, List<TileCoord>? taken)
        {
            Map map = world.Map;
            int[] known = world.KnownObstacles(world.TeamOf(entity.OwnerId));
            TileCoord from = TileCoord.FromPosition(entity.Position);
            TileCoord? best = null;
            long bestDistance = long.MaxValue;
            for (int y = origin.Y - 1; y <= origin.Y + height; y++)
            {
                for (int x = origin.X - 1; x <= origin.X + width; x++)
                {
                    var tile = new TileCoord(x, y);
                    if (!IsAdjacent(tile, origin, width, height)
                        || !map.IsInside(tile)
                        || !map.IsPassable(entity.MovementIndex, x, y)
                        || known[(y * map.Width) + x] != ObstacleLayer.Empty
                        || (taken != null && taken.Contains(tile))
                        || !map.Regions.AreConnected(entity.MovementIndex, from, tile))
                    {
                        continue;
                    }

                    var offset = tile.Center - entity.Position;
                    long distance = (offset.X.Raw * offset.X.Raw) + (offset.Y.Raw * offset.Y.Raw);
                    if (distance < bestDistance)
                    {
                        best = tile;
                        bestDistance = distance;
                    }
                }
            }

            return best;
        }

        /// <summary>Započítá neúspěšný pokus; po <see cref="MaxRetries"/> úkol zruší.</summary>
        private static bool CountRetry(Constructor constructor)
        {
            constructor.Retries++;
            if (constructor.Retries > MaxRetries)
            {
                constructor.ClearTask();
                return false;
            }

            return true;
        }

        /// <summary>Leží dlaždice v 8-okolí obdélníku (sousedí s ním, ale není v něm)?</summary>
        private static bool IsAdjacent(TileCoord tile, TileCoord origin, int width, int height)
        {
            bool nearby = tile.X >= origin.X - 1 && tile.X <= origin.X + width
                && tile.Y >= origin.Y - 1 && tile.Y <= origin.Y + height;
            bool inside = tile.X >= origin.X && tile.X < origin.X + width
                && tile.Y >= origin.Y && tile.Y < origin.Y + height;
            return nearby && !inside;
        }
    }
}
