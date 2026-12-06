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
    /// stavitel; každý stavitel u stavby přidá 1 „krok práce“ za krok
    /// (2 stavitelé = 2× rychleji, PROVIZORNÍ lineárně). Hotovo při
    /// <c>build_time</c>. Stavitel, který odejde, stavbu zastaví; dokončit ji
    /// může kterýkoli vlastní stavitel (<see cref="Commands.ContinueBuildCommand"/>).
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
    /// v pevném pořadí, vše celočíselně.
    /// </para>
    /// </remarks>
    public static class ConstructionSystem
    {
        /// <summary>Kolikrát po sobě smí stavitel nedojít na místo, než úkol vzdá (jako u těžby).</summary>
        public const int MaxRetries = 3;

        /// <summary>Jeden krok stavby: stavitelé (cesta, zahájení, práce), pak budovy (vyklizení, dokončení).</summary>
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

                if (constructor.Phase == ConstructPhase.ToSite)
                {
                    StepToSite(world, entity, constructor);
                }
                else
                {
                    StepBuilding(world, entity, constructor);
                }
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
                else if (building.State == BuildingState.UnderConstruction && building.BuildProgress >= building.Type.BuildTime)
                {
                    building.State = BuildingState.Complete;
                    world.Notify(building.OwnerId, NotificationKind.BuildCompleted, BuildProblem.None, "Stavba dokončena: " + building.Type.Name + ".");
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

                constructor.Phase = ConstructPhase.Building;
                constructor.SiteId = site.Id;
                constructor.Retries = 0;
                StepBuilding(world, entity, constructor);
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

            // Krok 4: odečíst přesně cenu a založit stavbu.
            world.GetResources(entity.OwnerId).Spend(type.Cost);
            Building started = world.StartConstruction(entity.OwnerId, type, constructor.SiteOrigin);
            constructor.Phase = ConstructPhase.Building;
            constructor.SiteId = started.Id;
            constructor.Retries = 0;
        }

        /// <summary>
        /// Stavění: stojí-li stavitel u stavby, která už blokuje plochu, přidá
        /// 1 krok práce. Hotová nebo zmizelá stavba → konec; odsunutý stavitel
        /// se vrátí (stanoviště), nebo si zvolí jinou dlaždici u plochy.
        /// </summary>
        private static void StepBuilding(World world, Entity entity, Constructor constructor)
        {
            if (!world.TryGetBuilding(constructor.SiteId, out Building? site) || site.IsComplete || site.OwnerId != entity.OwnerId)
            {
                constructor.ClearTask();
                return;
            }

            if (entity.HasMoveTarget)
            {
                return;
            }

            if (!IsAdjacent(TileCoord.FromPosition(entity.Position), site.Origin, site.Width, site.Height))
            {
                if (!entity.HasHome)
                {
                    constructor.Phase = ConstructPhase.ToSite;
                    GoToWorkTile(world, entity, constructor, site.Type);
                }

                return;
            }

            if (site.State == BuildingState.UnderConstruction && site.BuildProgress < site.Type.BuildTime)
            {
                site.BuildProgress++;
            }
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
        /// Je jednotka stavitelem této stavby, který u ní stojí a staví? Takový
        /// plochu neblokuje – stojí na dlaždici vedle ní a jeho kruh smí do plochy
        /// mírně zasahovat (větší poloměr). Stavitel téže stavby, který přes
        /// plochu teprve jde, ji ale blokuje jako kdokoli jiný.
        /// </summary>
        private static bool IsWorkingOn(Entity unit, Building building)
        {
            Constructor? constructor = unit.Constructor;
            return constructor != null && constructor.Phase == ConstructPhase.Building && constructor.SiteId == building.Id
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
