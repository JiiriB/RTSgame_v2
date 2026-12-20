using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Combat;
using Rts.Sim.Systems.Movement;

namespace Rts.Sim.Systems
{
    /// <summary>
    /// Výroba jednotek (úkol 4.4): fronta výroby hotových budov, kontrola
    /// surovin a limitu populace, výstup hotové jednotky z budovy a bod
    /// shromáždění.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Postup jedné položky.</b> Zařazením (<see cref="Commands.ProduceUnitCommand"/>)
    /// se odečte celá cena (všech 6 surovin) a populace se REZERVUJE. Budova
    /// vyrábí vždy jen první položku fronty: každý krok přidá 1 k průběhu;
    /// při <c>build_time</c> je jednotka hotová. Pak se zkontroluje limit
    /// populace a volná dlaždice kolem budovy. Když obojí projde, jednotka
    /// vznikne (teprve teď se započítá do populace), položka zmizí a další
    /// začne v příštím kroku od nuly. Když neprojde, výroba zůstane na 100 %
    /// a celá fronta čeká – hráč dostane hlášku JEDNOU (<see cref="Building.Hold"/>).
    /// </para>
    /// <para>
    /// <b>Limit populace – rozhodnutí úkolu 4.4.</b> Hlídá se už při ZAŘAZENÍ:
    /// populace existujících jednotek + rezervace všech front hráče + nová
    /// jednotka ≤ limit. Proč ne až při dokončení: hráč by zaplatil a jednotka
    /// by pak donekonečna čekala v budově se zamčenými surovinami; takhle se to
    /// dozví hned při kliknutí. Při dokončení se limit kontroluje znovu jen jako
    /// pojistka – populaci mohou mimo výrobu zvýšit převzaté jednotky spoluhráče
    /// (CLAUDE.md: „hráč pak nemůže vyrábět, dokud pod limit neklesne“).
    /// </para>
    /// <para>
    /// DETERMINISMUS: budovy v pořadí ID, dlaždice kolem budovy v pevném pořadí
    /// (<see cref="ExitRing"/>), vzdálenosti celočíselně (druhé mocniny v <c>long</c>).
    /// Nová jednotka dostane další ID – pořadí vzniku je tedy dané pořadím budov.
    /// </para>
    /// </remarks>
    public static class ProductionSystem
    {
        /// <summary>
        /// Jeden krok výroby všech hotových budov.
        /// </summary>
        public static void Step(World world)
        {
            // Populace hráčů se spočítá líně, až když se nějaká jednotka dokončí
            // (průchod všemi jednotkami jen v krocích, kdy je co kontrolovat).
            int[]? population = null;

            // DETERMINISMUS: seznam budov je seřazený podle ID. Index (ne foreach):
            // vznik jednotky budovy nemění, ale pravidla iterace jsou tak zřejmá.
            IReadOnlyList<Building> buildings = world.Buildings;
            for (int i = 0; i < buildings.Count; i++)
            {
                Building building = buildings[i];
                if (building.RallyTargetId.IsValid)
                {
                    TrackRallyTarget(world, building);
                }

                if (!building.IsComplete || building.ProductionQueue.Count == 0)
                {
                    continue;
                }

                UnitDef unitType = building.ProductionQueue[0].UnitType;
                if (building.ProductionProgress < unitType.BuildTime)
                {
                    building.ProductionProgress++;
                    if (building.ProductionProgress < unitType.BuildTime)
                    {
                        continue;
                    }
                }

                population ??= CountPopulation(world);
                TryComplete(world, building, unitType, population);
            }
        }

        /// <summary>
        /// Proč jednotku <paramref name="unitTypeId"/> nejde zařadit do fronty
        /// budovy <paramref name="buildingId"/> hráče <paramref name="playerId"/>,
        /// nebo <see cref="ProductionProblem.None"/>.
        /// </summary>
        /// <remarks>
        /// Volá ji příkaz při validaci; prezentace ji může volat předem (zašedlé
        /// tlačítko s důvodem). Kontroluje vše, co CLAUDE.md a úkol 4.4 požadují:
        /// vlastní hotovou budovu, jednotku z jejího <c>produces</c>, cenu všech
        /// surovin, limit populace včetně rezervací a délku fronty.
        /// </remarks>
        public static ProductionProblem CheckEnqueue(World world, int playerId, EntityId buildingId, string unitTypeId)
        {
            if (!World.IsValidPlayer(playerId) || !world.TryGetBuilding(buildingId, out Building? building)
                || building.OwnerId != playerId || !building.IsComplete)
            {
                return ProductionProblem.NoBuilding;
            }

            UnitDef? unitType = world.Map.FindUnitType(unitTypeId);
            if (unitType == null || !Building.Produces(building.Type, unitType.Id))
            {
                return ProductionProblem.NotProduced;
            }

            // Úkol 4.5: každá budova má vlastní frontu o nejvýš ProductionQueueLimit
            // položkách (z dat, 5) včetně rozpracované. Kontroluje se PŘED cenou –
            // odmítnutá šestá položka tak nic neodečte.
            if (building.ProductionQueue.Count >= world.ProductionQueueLimit)
            {
                return ProductionProblem.QueueFull;
            }

            if (!world.GetResources(playerId).CanAfford(unitType.Cost))
            {
                return ProductionProblem.NotEnoughResources;
            }

            // Rozhodnutí úkolu 4.4: limit se hlídá při zařazení i s rezervacemi front.
            long wanted = (long)world.GetPopulation(playerId) + world.GetReservedPopulation(playerId) + unitType.Population;
            if (wanted > world.PopulationLimit)
            {
                return ProductionProblem.PopulationLimit;
            }

            return ProductionProblem.None;
        }

        /// <summary>
        /// Zařadí jednotku do fronty a odečte celou cenu (volá se po úspěšné
        /// kontrole). Položka si zaplacenou částku uloží (úkol 4.5) – vracení
        /// se pak řídí jí, ne pozdější cenou v datech.
        /// </summary>
        internal static void Enqueue(World world, Building building, UnitDef unitType)
        {
            IReadOnlyList<ResourceAmount> paid = unitType.Cost;
            world.GetResources(building.OwnerId).Spend(paid);
            building.Enqueue(unitType, paid);
        }

        /// <summary>
        /// Zruší položku fronty a vrátí 100 % její ZAPLACENÉ ceny (rozhodnuto,
        /// úkol 4.5). Byla-li rozpracovaná (i hotová a čekající na výstup), další
        /// položka začne od nuly.
        /// </summary>
        internal static void Cancel(World world, Building building, int index)
        {
            ProductionItem item = building.RemoveItemAt(index);
            world.GetResources(building.OwnerId).Refund(item.PaidCost);
        }

        /// <summary>
        /// Rozteč cílových míst u bodu shromáždění budovy: 2 × největší kolizní
        /// poloměr ze všech jednotek, které budova vyrábí, + mezera. Pevná pro
        /// budovu – jednotky téhož bodu tak dostanou stejné rozložení míst
        /// (viz <see cref="SharedArrival"/>).
        /// </summary>
        internal static Fix RallySpacing(World world, BuildingDef type)
        {
            Fix maxRadius = Fix.Zero;
            foreach (string unitId in type.Produces)
            {
                UnitDef? unit = world.Map.FindUnitType(unitId);
                if (unit != null)
                {
                    maxRadius = Fix.Max(maxRadius, unit.CollisionRadius);
                }
            }

            return (maxRadius * 2) + MovementTuning.SlotGap;
        }

        /// <summary>
        /// Najde dlaždici, na kterou může hotová jednotka vyjít: sousedí s budovou
        /// (8-okolí obdélníku, i rohy), je pro její způsob pohybu průchozí, není na ní
        /// budova, základy ani ložisko (pro letce ne – ty překážky neblokují) a jednotka
        /// postavená na její střed by se nezanořila do žádné jednotky téže vrstvy
        /// kolizí (pozemní / letci).
        /// </summary>
        /// <remarks>
        /// Výběr: s bodem shromáždění dlaždice nejbližší k němu (středem), bez něj
        /// první volná v pevném pořadí <see cref="ExitRing"/>; shodu vzdáleností
        /// rozhoduje také to pořadí (ostrá nerovnost – vyhrává dřívější).
        /// VÝKON: jednotky se nejdřív vyberou jedním průchodem do malého okolí
        /// budovy, pak se kontroluje jen okolo 2·(š + v) + 4 dlaždic.
        /// </remarks>
        /// <returns>Dlaždice, nebo null, když je budova ze všech stran zablokovaná.</returns>
        public static TileCoord? FindExitTile(World world, Building building, UnitDef unitType)
        {
            Map map = world.Map;
            int movementIndex = map.Movement.IndexOfMovement(unitType.MovementType);
            if (movementIndex < 0)
            {
                return null;
            }

            bool air = !map.Movement.MovementTypes[movementIndex].UsesPathfinding;
            Fix radius = unitType.CollisionRadius;
            List<Entity> nearby = NearbyUnits(world, building, air, radius);

            TileCoord? best = null;
            long bestDistance = long.MaxValue;
            foreach (TileCoord tile in ExitRing(building.Origin, building.Width, building.Height))
            {
                if (!IsFreeExit(world, tile, movementIndex, air, radius, nearby))
                {
                    continue;
                }

                if (!building.HasRallyPoint)
                {
                    // Bez bodu shromáždění rozhoduje jen pevné pořadí – první volná.
                    return tile;
                }

                FixVec2 offset = tile.Center - building.RallyPoint;
                long distance = (offset.X.Raw * offset.X.Raw) + (offset.Y.Raw * offset.Y.Raw);
                if (distance < bestDistance)
                {
                    best = tile;
                    bestDistance = distance;
                }
            }

            return best;
        }

        /// <summary>
        /// Dlaždice kolem obdélníku v PEVNÉM pořadí (DETERMINISMUS): spodní řada
        /// zleva doprava (i oba spodní rohy), pravý sloupec zdola nahoru, horní
        /// řada zprava doleva (i oba horní rohy), levý sloupec shora dolů. Jednotka
        /// bez bodu shromáždění tak vyjde přednostně „před“ budovu (spodní strana
        /// je při výchozím pohledu kamery ke hráči). Dlaždice mimo mapu se vynechají
        /// až při kontrole.
        /// </summary>
        public static IEnumerable<TileCoord> ExitRing(TileCoord origin, int width, int height)
        {
            int left = origin.X - 1;
            int right = origin.X + width;
            int top = origin.Y - 1;
            int bottom = origin.Y + height;

            for (int x = left; x <= right; x++)
            {
                yield return new TileCoord(x, bottom);
            }

            for (int y = bottom - 1; y > top; y--)
            {
                yield return new TileCoord(right, y);
            }

            for (int x = right; x >= left; x--)
            {
                yield return new TileCoord(x, top);
            }

            for (int y = top + 1; y < bottom; y++)
            {
                yield return new TileCoord(left, y);
            }
        }

        /// <summary>
        /// Položka je hotová: zkontroluje limit populace a výstup; když projdou,
        /// jednotka vznikne a dostane rozkaz podle bodu shromáždění.
        /// </summary>
        private static void TryComplete(World world, Building building, UnitDef unitType, int[] population)
        {
            int owner = building.OwnerId;
            if (population[owner] + unitType.Population > world.PopulationLimit)
            {
                SetHold(world, building, ProductionHold.PopulationLimit, ProductionProblem.PopulationLimit);
                return;
            }

            TileCoord? exit = FindExitTile(world, building, unitType);
            if (exit == null)
            {
                SetHold(world, building, ProductionHold.NoExit, ProductionProblem.NoExit);
                return;
            }

            // Jednotka skutečně vzniká – teprve teď se započítá do populace.
            building.RemoveItemAt(0);
            Entity unit = world.CreateUnit(owner, unitType, exit.Value.Center);
            population[owner] += unitType.Population;
            world.Notify(owner, NotificationKind.UnitProduced, ProductionProblem.None, "Jednotka vyrobena: " + unitType.Name + ".");
            ApplyRallyPoint(world, building, unit);
        }

        /// <summary>
        /// Výroba čeká z důvodu <paramref name="hold"/>. Hláška hráči jen při
        /// ZMĚNĚ důvodu – jednou za čekání, ne každý krok.
        /// </summary>
        private static void SetHold(World world, Building building, ProductionHold hold, ProductionProblem problem)
        {
            if (building.Hold == hold)
            {
                return;
            }

            building.Hold = hold;
            world.Notify(building.OwnerId, NotificationKind.ProductionBlocked, problem, ProductionProblemText.Describe(problem));
        }

        /// <summary>
        /// Bod shromáždění na nepřátelském objektu (úkol 5.4) sleduje cíl podle toho,
        /// co ví tým vlastníka budovy:
        /// <list type="bullet">
        /// <item>jednotka, kterou tým vidí → bod se posune na její pozici;</item>
        /// <item>jednotka, kterou nevidí → bod zůstane na posledním známém místě;</item>
        /// <item>budova, kterou tým zná (i v mlze, naposledy viděná) → její střed;</item>
        /// <item>cíl zničen (jednotka neexistuje, budovu tým už nezná – zničenou budovu
        /// v mlze si pamatuje, dokud místo neuvidí) → bod se změní na bod na zemi
        /// v posledním známém místě cíle.</item>
        /// </list>
        /// </summary>
        /// <remarks>
        /// Běží každý krok jen pro budovy s bodem na objektu (jich je málo). Poznámka
        /// k mlze: jednotka zabitá v mlze změní bod na bod na zemi hned, i když to tým
        /// neviděl. Chování nových jednotek je stejné (jdou na poslední známé místo
        /// útokem za pohybu), liší se jen zobrazení bodu v HUD – k potvrzení.
        /// </remarks>
        private static void TrackRallyTarget(World world, Building building)
        {
            int team = world.TeamOf(building.OwnerId);
            if (world.TryGetEntity(building.RallyTargetId, out Entity? unit))
            {
                if (world.AreAllies(building.OwnerId, unit.OwnerId))
                {
                    // Spřátelená jednotka (úkol 5.5) – tým ji vidí vždy, bod jde s ní.
                    // (Posouvá ho už FollowSystem před soubojem; tady jen pro úplnost.)
                    building.MoveRallyPoint(unit.Position);
                }
                else if (TargetSearch.IsVisibleTo(world, team, unit))
                {
                    building.MoveRallyPoint(unit.Position);
                }

                return;
            }

            KnownObject? known = world.Fog.GetKnowledge(team).Find(building.RallyTargetId);
            if (known != null && known.Kind == KnownObjectKind.Building)
            {
                building.MoveRallyPoint(CombatGeometry.RectCenter(known.Origin, known.Width, known.Height));
                return;
            }

            building.ClearRallyTarget();
        }

        /// <summary>
        /// Rozkaz nové jednotce podle bodu shromáždění budovy:
        /// <list type="bullet">
        /// <item>bez bodu – stojí, kde vznikla (to je její stanoviště);</item>
        /// <item>bod na vlastní nebo spojenecké jednotce (úkol 5.5) – každá nová jednotka
        /// (i stavitel) ji následuje (<see cref="FollowSystem"/>) s vlastním rozkazem
        /// a společnými cílovými místy budovy;</item>
        /// <item>bod na nepřátelském objektu (úkol 5.4) – bojová jednotka, která na cíl
        /// smí útočit, dostane útok za pohybu s cílem bodu (cíl má přednost před
        /// ostatními nepřáteli, kdykoli ho tým vidí). Bojová jednotka, která na cíl
        /// útočit nesmí (bojovník zblízka a letec), dostane útok za pohybu na jeho
        /// místo – „jen dojde k němu“. Stavitel a jednotka bez útoku jen dojdou
        /// (PROVIZORNÍ);</item>
        /// <item>bod na ložisku, které tým zná a v němž podle znalosti něco je,
        /// a jednotka tu surovinu umí těžit – začne ho těžit podle pravidel
        /// úkolu 4.2 (<c>max_workers</c>, čekání, hledání dalšího ložiska…);</item>
        /// <item>jinak – jde na bod (standardní pohyb: hledání cesty podle znalosti
        /// týmu, společná cílová místa bodu). Ložisko, které tým už nezná
        /// (vytěžené), se tak chová jako bod na zemi; bojovník u ložiska jen stojí.</item>
        /// </list>
        /// </summary>
        private static void ApplyRallyPoint(World world, Building building, Entity unit)
        {
            if (!building.HasRallyPoint)
            {
                return;
            }

            if (building.RallyDepositId.IsValid && unit.Gatherer != null && unit.UnitType != null)
            {
                KnownObject? known = world.Fog.GetKnowledge(world.TeamOf(unit.OwnerId)).Find(building.RallyDepositId);
                if (known != null && known.IsGatherableDeposit && unit.UnitType.CanGatherResource(known.DepositType!.ResourceId))
                {
                    GatheringSystem.Assign(world, new[] { unit }, known);
                    return;
                }
            }

            var arrival = new SharedArrival(building.RallyArrivalGroup, world.PopulationLimit, RallySpacing(world, building.Type));
            if (building.RallyTargetId.IsValid && world.TryGetEntity(building.RallyTargetId, out Entity? friend)
                && FollowSystem.CanFollow(world, unit, friend))
            {
                FollowSystem.AssignRally(world, unit, friend, arrival);
                return;
            }

            Combatant? combatant = unit.Combatant;
            if (building.RallyTargetId.IsValid && combatant != null && unit.UnitType != null
                && unit.UnitType.Role != UnitRole.Builder && unit.UnitType.Damage > 0)
            {
                EntityId objective = CanAttackObjective(world, unit, building.RallyTargetId) ? building.RallyTargetId : EntityId.None;
                combatant.SetAttackMove(building.RallyPoint, objective);
            }

            MoveOrderPlanner.IssueRally(world, unit, building.RallyPoint, arrival);
        }

        /// <summary>
        /// Smí jednotka na cíl bodu shromáždění útočit podle pravidla „Cíle útoku“?
        /// Jednotka-cíl, která právě existuje, podle svého druhu (letec / pozemní);
        /// jinak je to budova (pozemní cíl). Neviditelnost tu nevadí – cíl se znovu
        /// ověří, až ho tým uvidí.
        /// </summary>
        private static bool CanAttackObjective(World world, Entity unit, EntityId objective)
        {
            if (world.TryGetEntity(objective, out Entity? target))
            {
                return TargetRules.CanTargetUnit(world.Map, unit, target);
            }

            return TargetRules.CanTargetBuilding(world.Map, unit);
        }

        /// <summary>Populace všech hráčů najednou (index = PlayerId) – jeden průchod jednotkami.</summary>
        private static int[] CountPopulation(World world)
        {
            var result = new int[GameWorld.Map.MaxPlayers];
            foreach (Entity entity in world.Entities)
            {
                result[entity.OwnerId] += entity.Population;
            }

            return result;
        }

        /// <summary>
        /// Jednotky téže vrstvy kolizí, které mohou zasahovat do dlaždic kolem
        /// budovy (obdélník rozšířený o 1 dlaždici + oba poloměry).
        /// </summary>
        private static List<Entity> NearbyUnits(World world, Building building, bool air, Fix radius)
        {
            Fix margin = Fix.One + radius + DataLimits.MaxCollisionRadius;
            Fix minX = Fix.FromInt(building.Origin.X) - margin;
            Fix minY = Fix.FromInt(building.Origin.Y) - margin;
            Fix maxX = Fix.FromInt(building.Origin.X + building.Width) + margin;
            Fix maxY = Fix.FromInt(building.Origin.Y + building.Height) + margin;
            var result = new List<Entity>();
            IReadOnlyList<MovementTypeDef> types = world.Map.Movement.MovementTypes;
            foreach (Entity entity in world.Entities)
            {
                bool entityAir = !types[entity.MovementIndex].UsesPathfinding;
                FixVec2 p = entity.Position;
                if (entityAir == air && p.X >= minX && p.X <= maxX && p.Y >= minY && p.Y <= maxY)
                {
                    result.Add(entity);
                }
            }

            return result;
        }

        /// <summary>Je dlaždice volná pro výstup jednotky (viz <see cref="FindExitTile"/>)?</summary>
        private static bool IsFreeExit(World world, TileCoord tile, int movementIndex, bool air, Fix radius, List<Entity> nearby)
        {
            Map map = world.Map;
            if (!map.IsInside(tile) || !map.IsPassable(movementIndex, tile.X, tile.Y))
            {
                return false;
            }

            if (!air && !world.IsAreaFree(tile, 1, 1))
            {
                return false;
            }

            FixVec2 center = tile.Center;
            foreach (Entity other in nearby)
            {
                // Zanoření = vzdálenost středů menší než součet poloměrů (dotyk je v pořádku).
                Fix contact = radius + other.CollisionRadius;
                FixVec2 offset = other.Position - center;
                long distanceSquared = (offset.X.Raw * offset.X.Raw) + (offset.Y.Raw * offset.Y.Raw);
                if (distanceSquared < contact.Raw * contact.Raw)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
