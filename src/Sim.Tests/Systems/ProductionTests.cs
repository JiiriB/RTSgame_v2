using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;
using Rts.Sim.Tests.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Výroba jednotek (úkol 4.4): fronta, cena a limit populace, zrušení,
    /// zničení budovy s frontou, výstup jednotky z obklopené budovy, bod
    /// shromáždění (na zemi i na ložisku), determinismus a snapshot.
    /// </summary>
    public class ProductionTests
    {
        /// <summary>Levý horní roh hlavní budovy hráče 0 (4 × 4: dlaždice 30–33 × 48–51).</summary>
        private static readonly TileCoord MainOrigin = new TileCoord(30, 48);

        /// <summary>Levý horní roh kasáren hráče 0 (3 × 3: dlaždice 60–62 × 50–52).</summary>
        private static readonly TileCoord BarracksOrigin = new TileCoord(60, 50);

        private static GameData Data => TestMaps.Data;

        private static UnitDef BuilderDef => Data.GetUnit("elves_builder");

        private static UnitDef ArcherDef => Data.GetUnit("elves_archer");

        private static UnitDef WarriorDef => Data.GetUnit("elves_warrior");

        private static BuildingDef BarracksDef => Data.GetBuilding("elves_barracks");

        // ------------------------------------------------------------------
        // Fronta, cena, populace
        // ------------------------------------------------------------------

        /// <summary>
        /// Zařazení odečte PŘESNĚ cenu všech surovin a populaci jen rezervuje;
        /// jednotka vznikne po <c>build_time</c> krocích (první krok výroby je už
        /// krok zařazení) a teprve tehdy se započítá do populace. Ověřuje
        /// základní tok peněz a populace – chyba by tu znamenala „jednotky zdarma“
        /// nebo dvojí odečtení.
        /// </summary>
        [Fact]
        public void Enqueue_DeductsExactCost_PopulationCountsOnlyAfterSpawn()
        {
            Simulation simulation = Match(EconomyWorld.Map());
            World world = simulation.World;
            Building barracks = world.CreateBuilding(0, BarracksDef, BarracksOrigin);
            int[] before = Stock(world);

            simulation.Order(tick => new ProduceUnitCommand(0, tick, barracks.Id, ArcherDef.Id));

            int[] paid = Expected(before, ArcherDef.Cost, -1);
            Assert.Equal(paid, Stock(world));
            ProductionItem item = Assert.Single(barracks.ProductionQueue);
            Assert.Equal(ArcherDef, item.UnitType);
            Assert.Equal(1, barracks.ProductionProgress);
            Assert.Equal(0, world.GetPopulation(0));
            Assert.Equal(ArcherDef.Population, world.GetReservedPopulation(0));

            int ticks = simulation.RunUntil(() => world.Entities.Count == 1, ArcherDef.BuildTime + 5, "lukostřelec vznikne");
            Assert.Equal(ArcherDef.BuildTime - 1, ticks);
            Assert.Contains(world.Notifications, n => n.Kind == NotificationKind.UnitProduced && n.PlayerId == 0);
            Entity archer = world.Entities[0];
            Assert.Equal(ArcherDef, archer.UnitType);
            Assert.Equal(0, archer.OwnerId);
            Assert.Equal(ArcherDef.Population, world.GetPopulation(0));
            Assert.Equal(0, world.GetReservedPopulation(0));
            Assert.Empty(barracks.ProductionQueue);
            Assert.Equal(paid, Stock(world));
        }

        /// <summary>
        /// Kontrola všech 6 surovin: bojovník stojí i ocel, které je na startu 0 –
        /// zařazení se odmítne, přestože bohatství je dost. Odmítnou se i cizí
        /// budova a jednotka, kterou budova nevyrábí. Nic se neodečte, hráč dostane důvod.
        /// </summary>
        [Fact]
        public void Enqueue_RejectsMissingResource_ForeignBuilding_WrongUnit()
        {
            Simulation simulation = Match(EconomyWorld.Map());
            World world = simulation.World;
            Building barracks = world.CreateBuilding(0, BarracksDef, BarracksOrigin);
            Building enemy = world.CreateBuilding(1, Data.GetBuilding("undead_barracks"), new TileCoord(90, 90));
            int[] before = Stock(world);
            Assert.Equal(0, world.Stock("steel"));
            Assert.Contains(WarriorDef.Cost, c => c.ResourceId == "steel" && c.Amount > 0);

            Assert.Equal(ProductionProblem.NotEnoughResources, new ProduceUnitCommand(0, 0, barracks.Id, WarriorDef.Id).Check(world));
            Assert.Equal(ProductionProblem.NoBuilding, new ProduceUnitCommand(0, 0, enemy.Id, "undead_warrior").Check(world));
            Assert.Equal(ProductionProblem.NotProduced, new ProduceUnitCommand(0, 0, barracks.Id, BuilderDef.Id).Check(world));

            simulation.Order(tick => new ProduceUnitCommand(0, tick, barracks.Id, WarriorDef.Id));
            PlayerNotification notice = Assert.Single(world.Notifications);
            Assert.Equal(NotificationKind.CommandRejected, notice.Kind);
            Assert.Equal(ProductionProblem.NotEnoughResources, notice.ProductionProblem);
            Assert.Empty(barracks.ProductionQueue);
            simulation.Run(WarriorDef.BuildTime + 5);
            Assert.Empty(world.Entities);
            Assert.Equal(before, Stock(world));
        }

        /// <summary>
        /// Se startovními surovinami (normální) jde vyrobit tolik stavitelů, kolik
        /// dovolí jejich cena (u obou ras bohatství a jídlo) – počet se počítá
        /// z dat, ne natvrdo, takže test hlídá pravidlo i po přeladění čísel.
        /// </summary>
        [Theory]
        [InlineData(0, "elves")]
        [InlineData(1, "undead")]
        public void NormalStartingResources_AllowBuildersByCost(int player, string race)
        {
            Simulation simulation = EconomyWorld.Create(EconomyWorld.Map());
            World world = simulation.World;
            RaceDef raceDef = Data.GetRace(race);
            UnitDef builder = Data.GetUnit(raceDef.Builder);
            TileCoord origin = player == 0 ? MainOrigin : new TileCoord(100, 100);
            Building main = world.CreateBuilding(player, Data.GetBuilding(raceDef.MainBuilding), origin);

            int expected = int.MaxValue;
            foreach (ResourceAmount cost in builder.Cost)
            {
                expected = Math.Min(expected, world.Stock(cost.ResourceId, player) / cost.Amount);
            }

            Assert.InRange(expected, 1, 50);
            int queued = 0;
            for (int i = 0; i < expected + 2; i++)
            {
                simulation.Order(tick => new ProduceUnitCommand(player, tick, main.Id, builder.Id));
                if (simulation.LastRejectedCommandCount == 0)
                {
                    queued++;
                }
            }

            Assert.Equal(expected, queued);
            Assert.Equal(expected, main.ProductionQueue.Count);
        }

        /// <summary>
        /// Limit populace – rozhodnutí: hlídá se při ZAŘAZENÍ i s rezervacemi
        /// front. S 198 populace jde zařadit stavitel (populace 2 → 200), druhý
        /// už ne; populace se započítá až vznikem jednotky.
        /// </summary>
        [Fact]
        public void PopulationLimit_IsCheckedAtEnqueue_IncludingQueuedUnits()
        {
            Simulation simulation = Match(EconomyWorld.Map());
            World world = simulation.World;
            Building main = world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            int limit = world.PopulationLimit;
            Assert.Equal(Data.Match.PopulationLimit, limit);
            int filler = limit - BuilderDef.Population;
            Assert.Equal(0, filler % WarriorDef.Population);
            FillPopulation(world, filler / WarriorDef.Population);
            Assert.Equal(filler, world.GetPopulation(0));

            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            Assert.Equal(0, simulation.LastRejectedCommandCount);
            Assert.Equal(filler, world.GetPopulation(0));
            int[] afterFirst = Stock(world);

            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            Assert.Equal(1, simulation.LastRejectedCommandCount);
            Assert.Equal(ProductionProblem.PopulationLimit, Assert.Single(world.Notifications).ProductionProblem);
            Assert.Equal(afterFirst, Stock(world));

            simulation.RunUntil(() => main.ProductionQueue.Count == 0, BuilderDef.BuildTime + 5, "stavitel vznikne");
            Assert.Equal(limit, world.GetPopulation(0));
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            Assert.Equal(1, simulation.LastRejectedCommandCount);
        }

        /// <summary>
        /// Pojistka při dokončení: populaci zvýšily jednotky mimo výrobu (jako po
        /// převzetí jednotek spoluhráče). Hotová jednotka nevznikne, výroba čeká
        /// na 100 % a hráč dostane hlášku jen jednou.
        /// </summary>
        [Fact]
        public void PopulationLimit_AtCompletion_WaitsAndNotifiesOnce()
        {
            Simulation simulation = Match(EconomyWorld.Map());
            World world = simulation.World;
            Building main = world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            FillPopulation(world, world.PopulationLimit / WarriorDef.Population);
            int units = world.Entities.Count;

            int notices = 0;
            for (int tick = 0; tick < BuilderDef.BuildTime + 100; tick++)
            {
                simulation.Run(1);
                notices += world.Notifications.Count(n => n.Kind == NotificationKind.ProductionBlocked && n.ProductionProblem == ProductionProblem.PopulationLimit);
            }

            Assert.Equal(1, notices);
            Assert.Equal(units, world.Entities.Count);
            Assert.Equal(ProductionHold.PopulationLimit, main.Hold);
            Assert.Equal(BuilderDef.BuildTime, main.ProductionProgress);
        }

        /// <summary>
        /// Zrušení vrací 100 % ceny. Zrušená rozpracovaná položka zahodí průběh –
        /// další začne od nuly. Zrušit neexistující položku nejde (příkaz se odmítne,
        /// nic se nevrátí – jinak by šlo „tisknout“ suroviny).
        /// </summary>
        [Fact]
        public void Cancel_Refunds100Percent_NextItemStartsFromZero()
        {
            Simulation simulation = Match(EconomyWorld.Map());
            World world = simulation.World;
            Building main = world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            int[] before = Stock(world);
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            simulation.Run(40);
            Assert.True(main.ProductionProgress > 30);
            int first = main.ProductionQueue[0].Id;
            int second = main.ProductionQueue[1].Id;

            simulation.Order(tick => new CancelProductionCommand(0, tick, main.Id, first));
            Assert.Equal(Expected(before, BuilderDef.Cost, -1), Stock(world));
            ProductionItem remaining = Assert.Single(main.ProductionQueue);
            Assert.Equal(second, remaining.Id);
            Assert.Equal(1, main.ProductionProgress); // začala od nuly a v tomto kroku přidala 1

            simulation.Order(tick => new CancelProductionCommand(0, tick, main.Id, first));
            Assert.Equal(1, simulation.LastRejectedCommandCount);
            simulation.Order(tick => new CancelProductionCommand(1, tick, main.Id, second));
            Assert.Equal(1, simulation.LastRejectedCommandCount); // cizí hráč nesmí

            simulation.Order(tick => new CancelProductionCommand(0, tick, main.Id, second));
            Assert.Empty(main.ProductionQueue);
            Assert.Equal(before, Stock(world));
            simulation.Run(BuilderDef.BuildTime + 5);
            Assert.Empty(world.Entities);
        }

        // ------------------------------------------------------------------
        // Zničení budovy
        // ------------------------------------------------------------------

        /// <summary>
        /// Zničení budovy s frontou vrátí přesně cenu VŠECH položek (i rozpracované);
        /// fronta i bod shromáždění zaniknou s budovou. Zničení budovy bez fronty
        /// nic nevrací.
        /// </summary>
        [Fact]
        public void DestroyBuilding_RefundsWholeQueue_EmptyQueueRefundsNothing()
        {
            Simulation simulation = Match(EconomyWorld.Map());
            World world = simulation.World;
            Building main = world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Building barracks = world.CreateBuilding(0, BarracksDef, BarracksOrigin);
            int[] before = Stock(world);
            for (int i = 0; i < 3; i++)
            {
                simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            }

            simulation.Order(tick => new SetRallyPointCommand(0, tick, main.Id, new TileCoord(45, 60).Center));
            simulation.Run(30);
            Assert.True(main.ProductionProgress > 0);
            Assert.True(main.HasRallyPoint);
            Assert.Equal(Expected(before, BuilderDef.Cost, -3), Stock(world));

            world.DestroyBuilding(main.Id);
            Assert.Equal(before, Stock(world));
            Assert.False(world.TryGetBuilding(main.Id, out _));
            Assert.Equal(0, world.GetReservedPopulation(0));
            simulation.Run(BuilderDef.BuildTime);
            Assert.Empty(world.Entities);

            world.DestroyBuilding(barracks.Id);
            Assert.Equal(before, Stock(world));
            Assert.Empty(world.Buildings);
        }

        // ------------------------------------------------------------------
        // Výstup z budovy
        // ------------------------------------------------------------------

        /// <summary>
        /// Kasárna obklopená ze všech stran – zleva skála, shora stromy, zprava
        /// a zespodu vlastní bojovníci: hotová jednotka NEVZNIKNE, výroba čeká na
        /// 100 %, populace se nezapočítá, hláška přijde jednou a další položka
        /// fronty nezačne. Když bojovník z jedné dlaždice odejde, jednotka vznikne
        /// právě tam.
        /// </summary>
        [Fact]
        public void BlockedExit_WaitsAt100Percent_ThenSpawnsOnFreedTile()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Terrain = (x, y) => x == 59 && y >= 49 && y <= 53 ? '#' : '.';
            for (int x = 60; x <= 63; x++)
            {
                map.Deposits.Add("tree " + x + " 49");
            }

            Simulation simulation = Match(map);
            World world = simulation.World;
            Building barracks = world.CreateBuilding(0, BarracksDef, BarracksOrigin);
            var guards = new List<Entity>();
            foreach (TileCoord tile in new[] { new TileCoord(63, 50), new TileCoord(63, 51), new TileCoord(63, 52), new TileCoord(63, 53), new TileCoord(60, 53), new TileCoord(61, 53), new TileCoord(62, 53) })
            {
                guards.Add(world.CreateUnit(0, WarriorDef, tile.Center));
            }

            Assert.Null(ProductionSystem.FindExitTile(world, barracks, ArcherDef));
            int population = world.GetPopulation(0);
            simulation.Order(tick => new ProduceUnitCommand(0, tick, barracks.Id, ArcherDef.Id));
            simulation.Order(tick => new ProduceUnitCommand(0, tick, barracks.Id, ArcherDef.Id));
            int secondItem = barracks.ProductionQueue[1].Id;

            int notices = 0;
            for (int tick = 0; tick < ArcherDef.BuildTime + 200; tick++)
            {
                simulation.Run(1);
                notices += world.Notifications.Count(n => n.Kind == NotificationKind.ProductionBlocked && n.ProductionProblem == ProductionProblem.NoExit);
            }

            Assert.Equal(1, notices);
            Assert.Equal(guards.Count, world.Entities.Count);
            Assert.Equal(population, world.GetPopulation(0));
            Assert.Equal(ArcherDef.BuildTime, barracks.ProductionProgress);
            Assert.Equal(ProductionHold.NoExit, barracks.Hold);
            Assert.Equal(2, barracks.ProductionQueue.Count);
            Assert.Equal(secondItem, barracks.ProductionQueue[1].Id);

            // Uvolnění jedné dlaždice: bojovník z [61, 53] odejde dolů.
            Entity leaving = guards[5];
            simulation.Order(tick => new MoveCommand(0, tick, leaving.Id, new TileCoord(61, 70).Center));
            simulation.RunUntil(() => world.Entities.Count == guards.Count + 1, 50, "lukostřelec vyjde");
            Entity archer = world.Entities[world.Entities.Count - 1];
            Assert.Equal(new TileCoord(61, 53), TileCoord.FromPosition(archer.Position));
            Assert.Equal(ProductionHold.None, barracks.Hold);
            Assert.Equal(secondItem, Assert.Single(barracks.ProductionQueue).Id);
            Assert.Equal(population + ArcherDef.Population, world.GetPopulation(0));
        }

        // ------------------------------------------------------------------
        // Bod shromáždění
        // ------------------------------------------------------------------

        /// <summary>
        /// Bez bodu shromáždění vyjde jednotka na první volnou dlaždici v pevném
        /// pořadí (spodní řada zleva) a zůstane tam stát.
        /// </summary>
        [Fact]
        public void NoRallyPoint_UnitStandsWhereItAppeared()
        {
            Simulation simulation = Match(EconomyWorld.Map());
            World world = simulation.World;
            Building main = world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            simulation.RunUntil(() => world.Entities.Count == 1, BuilderDef.BuildTime + 5, "stavitel vznikne");

            Entity builder = world.Entities[0];
            var expected = new TileCoord(MainOrigin.X - 1, MainOrigin.Y + EconomyWorld.ElfMain.Height);
            Assert.Equal(expected.Center, builder.Position);
            Assert.False(builder.HasMoveTarget);
            simulation.Run(50);
            Assert.Equal(expected.Center, builder.Position);
        }

        /// <summary>
        /// S bodem shromáždění vznikne jednotka na sousední dlaždici nejbližší
        /// k bodu a dojde na něj – i když je bod v mlze (neprozkoumaná oblast),
        /// cestu hledá podle znalosti týmu.
        /// </summary>
        [Fact]
        public void RallyPoint_UnitAppearsNearestToPoint_AndWalksThereThroughFog()
        {
            Simulation simulation = Match(EconomyWorld.Map());
            World world = simulation.World;
            Building barracks = world.CreateBuilding(0, BarracksDef, BarracksOrigin);
            FixVec2 point = new TileCoord(110, 51).Center;
            int team = world.TeamOf(0);
            Assert.Equal(TileVisibility.Unexplored, world.Fog.GetVisibility(team, new TileCoord(110, 51)));

            var rally = new SetRallyPointCommand(0, world.CurrentTick, barracks.Id, point);
            Assert.True(rally.IsValid(world));
            simulation.Order(tick => new SetRallyPointCommand(0, tick, barracks.Id, point));
            simulation.Order(tick => new ProduceUnitCommand(0, tick, barracks.Id, ArcherDef.Id));
            simulation.RunUntil(() => world.Entities.Count == 1, ArcherDef.BuildTime + 5, "lukostřelec vznikne");

            Entity archer = world.Entities[0];
            Assert.Equal(new TileCoord(BarracksOrigin.X + BarracksDef.Width, 51), TileCoord.FromPosition(archer.Position));
            Assert.True(archer.HasMoveTarget);
            Assert.Equal(barracks.RallyArrivalGroup, archer.ArrivalGroupId);
            simulation.RunUntil(() => !archer.HasMoveTarget, 600, "lukostřelec dojde");
            Assert.True(FixVec2.Distance(archer.Position, point) <= Fix.FromFraction(1, 4));
        }

        /// <summary>
        /// Víc jednotek z jedné budovy: každá má vlastní rozkaz (vlastní
        /// <c>MoveOrderId</c>), ale u bodu se rozmístí podle společných cílových
        /// míst – každá na jiném místě, bez překryvu, v těsném shluku kolem bodu.
        /// </summary>
        [Fact]
        public void RallyPoint_SeveralUnits_SpreadIntoSharedSlots()
        {
            Simulation simulation = Match(EconomyWorld.Map());
            World world = simulation.World;
            Building main = world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            FixVec2 point = new TileCoord(45, 62).Center;
            const int count = 5;
            simulation.Order(tick => new SetRallyPointCommand(0, tick, main.Id, point));
            for (int i = 0; i < count; i++)
            {
                simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            }

            simulation.RunUntil(
                () => world.Entities.Count == count && world.Entities.All(e => !e.HasMoveTarget && !e.HasHome),
                (count * BuilderDef.BuildTime) + 600,
                "všichni stavitelé dojdou");

            IReadOnlyList<Entity> units = world.Entities;
            Assert.Equal(count, units.Select(u => u.MoveOrderId).Distinct().Count());
            Assert.All(units, u => Assert.Equal(main.RallyArrivalGroup, u.ArrivalGroupId));
            Assert.All(units, u => Assert.NotEqual(Entity.NoSlot, u.SlotIndex));
            Assert.Equal(count, units.Select(u => u.SlotIndex).Distinct().Count());
            for (int a = 0; a < count; a++)
            {
                Assert.True(FixVec2.Distance(units[a].Position, point) <= Fix.FromInt(2), "jednotka " + a + " je daleko od bodu: " + string.Join("; ", units.Select(u => u.Position + " slot " + u.SlotIndex + " home " + u.HasHome)));
                for (int b = a + 1; b < count; b++)
                {
                    Fix gap = FixVec2.Distance(units[a].Position, units[b].Position) - units[a].CollisionRadius - units[b].CollisionRadius;
                    Assert.True(gap >= -Fix.FromFraction(1, 16), "překryv " + a + "/" + b);
                }
            }
        }

        /// <summary>
        /// Přenastavení bodu ovlivní jen NOVĚ vyrobené jednotky: první jde dál
        /// na původní bod, druhá na nový. Zrušení bodu („žádný“) funguje.
        /// </summary>
        [Fact]
        public void RallyPoint_Change_AffectsOnlyNewUnits()
        {
            Simulation simulation = Match(EconomyWorld.Map());
            World world = simulation.World;
            Building main = world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            FixVec2 first = new TileCoord(45, 62).Center;
            FixVec2 second = new TileCoord(15, 70).Center;
            simulation.Order(tick => new SetRallyPointCommand(0, tick, main.Id, first));
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            simulation.RunUntil(() => world.Entities.Count == 1, BuilderDef.BuildTime + 5, "první stavitel");
            int firstGroup = main.RallyArrivalGroup;

            simulation.Order(tick => new SetRallyPointCommand(0, tick, main.Id, second));
            Assert.NotEqual(firstGroup, main.RallyArrivalGroup);
            simulation.RunUntil(() => world.Entities.Count == 2 && world.Entities.All(e => !e.HasMoveTarget), BuilderDef.BuildTime + 600, "oba dojdou");

            Assert.True(FixVec2.Distance(world.Entities[0].Position, first) <= Fix.One);
            Assert.True(FixVec2.Distance(world.Entities[1].Position, second) <= Fix.One);

            simulation.Order(tick => SetRallyPointCommand.Clear(0, tick, main.Id));
            Assert.False(main.HasRallyPoint);
            Assert.Equal(0, main.RallyArrivalGroup);
        }

        /// <summary>
        /// Bod na ložisku: nový stavitel automaticky začne ložisko těžit podle
        /// pravidel 4.2 (surovina pak přibývá ve skladu).
        /// </summary>
        [Fact]
        public void RallyOnDeposit_NewBuilderStartsGathering()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("gold_mine_large 40 40");
            Simulation simulation = Match(map);
            World world = simulation.World;
            Building main = world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            ResourceDeposit mine = world.Deposits[0];
            simulation.Order(tick => new SetRallyPointCommand(0, tick, main.Id, mine.Id));
            Assert.Equal(mine.Id, main.RallyDepositId);
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            simulation.RunUntil(() => world.Entities.Count == 1, BuilderDef.BuildTime + 5, "stavitel vznikne");

            Entity builder = world.Entities[0];
            Assert.Equal(mine.Id, builder.Gatherer!.DepositId);
            Assert.NotEqual(GatherPhase.Idle, builder.Gatherer.Phase);
            int wealth = world.Stock("wealth");
            simulation.RunUntil(() => world.Stock("wealth") > wealth, 400, "první zlato ve skladu");
        }

        /// <summary>
        /// Bod na ložisku dodrží <c>max_workers</c> (4.2): pět stavitelů právě
        /// jde k velkému dolu, šestý (nový z výroby) čeká na místo – víc než pět
        /// najednou místo nedrží v žádném kroku.
        /// </summary>
        [Fact]
        public void RallyOnDeposit_RespectsMaxWorkers()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("gold_mine_large 40 40");
            Simulation simulation = Match(map);
            World world = simulation.World;
            Building main = world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            ResourceDeposit mine = world.Deposits[0];
            int maxWorkers = mine.Type.MaxWorkers;
            var workers = new List<EntityId>();
            for (int i = 0; i < maxWorkers; i++)
            {
                workers.Add(world.Builder(46 + i, 36).Id);
            }

            simulation.Order(tick => new SetRallyPointCommand(0, tick, main.Id, mine.Id));
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            simulation.RunUntil(() => main.ProductionProgress == BuilderDef.BuildTime - 2, BuilderDef.BuildTime, "skoro hotovo");
            simulation.Order(tick => new GatherCommand(0, tick, workers, mine.Id));
            simulation.RunUntil(() => world.Entities.Count == maxWorkers + 1, 5, "šestý stavitel");

            Entity sixth = world.Entities[world.Entities.Count - 1];
            Assert.Equal(GatherPhase.WaitingForSlot, sixth.Gatherer!.Phase);
            Assert.Equal(mine.Id, sixth.Gatherer.DepositId);
            for (int tick = 0; tick < 400; tick++)
            {
                simulation.Run(1);
                Assert.True(world.Entities.Count(e => e.Gatherer!.HoldsSlot && e.Gatherer.DepositId == mine.Id) <= maxWorkers);
            }
        }

        /// <summary>
        /// Bojovník (neumí těžit) s bodem na ložisku jen dojde k ložisku a stojí.
        /// </summary>
        [Fact]
        public void RallyOnDeposit_NonGathererWalksThereAndStands()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("gold_mine_large 70 40");
            Simulation simulation = Match(map);
            World world = simulation.World;
            Building barracks = world.CreateBuilding(0, BarracksDef, BarracksOrigin);
            ResourceDeposit mine = world.Deposits[0];
            simulation.Order(tick => new SetRallyPointCommand(0, tick, barracks.Id, mine.Id));
            simulation.Order(tick => new ProduceUnitCommand(0, tick, barracks.Id, ArcherDef.Id));
            simulation.RunUntil(() => world.Entities.Count == 1, ArcherDef.BuildTime + 5, "lukostřelec vznikne");

            Entity archer = world.Entities[0];
            Assert.Null(archer.Gatherer);
            Assert.True(archer.HasMoveTarget);
            simulation.RunUntil(() => !archer.HasMoveTarget, 400, "lukostřelec dojde");
            FixVec2 mineCenter = new FixVec2(Fix.FromInt(70) + Fix.FromFraction(3, 2), Fix.FromInt(40) + Fix.FromFraction(3, 2));
            Assert.True(FixVec2.Distance(archer.Position, mineCenter) <= Fix.FromInt(3));
            simulation.Run(50);
            Assert.False(archer.HasMoveTarget);
        }

        /// <summary>
        /// Ložisko pod bodem zmizelo (vytěžený strom, tým to viděl): bod zůstává
        /// na jeho místě jako bod na zemi – nový stavitel tam jen dojde a netěží.
        /// </summary>
        [Fact]
        public void RallyOnVanishedDeposit_BehavesAsGroundPoint()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 38 56");
            Simulation simulation = Match(map);
            World world = simulation.World;
            Building main = world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            ResourceDeposit tree = world.Deposits[0];
            simulation.Order(tick => new SetRallyPointCommand(0, tick, main.Id, tree.Id));
            FixVec2 point = main.RallyPoint;
            world.RemoveDeposit(tree.Id);
            simulation.Run(1);
            Assert.Null(world.Fog.GetKnowledge(world.TeamOf(0)).Find(tree.Id));

            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, BuilderDef.Id));
            simulation.RunUntil(() => world.Entities.Count == 1, BuilderDef.BuildTime + 5, "stavitel vznikne");
            Entity builder = world.Entities[0];
            Assert.Equal(GatherPhase.Idle, builder.Gatherer!.Phase);
            simulation.RunUntil(() => !builder.HasMoveTarget, 300, "stavitel dojde");
            Assert.True(FixVec2.Distance(builder.Position, point) <= Fix.FromFraction(1, 4));
            Assert.Equal(GatherPhase.Idle, builder.Gatherer.Phase);
        }

        /// <summary>
        /// Stavitel, který surovinu ložiska těžit neumí (<c>can_gather</c> jen dřevo),
        /// s bodem na zlatém dole jen dojde a stojí; ani ruční příkaz k těžbě zlata
        /// pro něj neplatí.
        /// </summary>
        [Fact]
        public void RallyOnDeposit_BuilderThatCannotGatherIt_OnlyWalks()
        {
            using var fixture = new DataFixture();
            fixture.Edit("races/elves/units/elves_builder.json", root => root["can_gather"] = new JsonArray("wood"));
            GameData data = fixture.Load();
            Assert.False(data.GetUnit("elves_builder").CanGatherResource("wealth"));

            MapTextBuilder mapText = EconomyWorld.Map();
            mapText.Deposits.Add("gold_mine_large 40 40");
            Map map = MapLoader.Parse(mapText.Build(), "can-gather.map", data);
            var simulation = new Simulation(1, map, data, new MatchSettings(new[] { new PlayerSetup(0, "elves"), new PlayerSetup(1, "undead") }, "normal", "high"));
            World world = simulation.World;
            Building main = world.CreateBuilding(0, data.GetBuilding("elves_main_building"), MainOrigin);
            ResourceDeposit mine = world.Deposits[0];
            simulation.Order(tick => new SetRallyPointCommand(0, tick, main.Id, mine.Id));
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, "elves_builder"));
            simulation.RunUntil(() => world.Entities.Count == 1, BuilderDef.BuildTime + 5, "stavitel vznikne");

            Entity builder = world.Entities[0];
            Assert.Equal(GatherPhase.Idle, builder.Gatherer!.Phase);
            Assert.True(builder.HasMoveTarget);
            simulation.RunUntil(() => !builder.HasMoveTarget, 300, "stavitel dojde");
            Assert.Equal(GatherPhase.Idle, builder.Gatherer.Phase);
            Assert.False(new GatherCommand(0, world.CurrentTick, builder.Id, mine.Id).IsValid(world));
        }

        // ------------------------------------------------------------------
        // Data
        // ------------------------------------------------------------------

        /// <summary>Limit populace je v datech (<c>match.json</c>) a má hodnotu z CLAUDE.md.</summary>
        [Fact]
        public void PopulationLimit_ComesFromData()
        {
            Assert.Equal(200, Data.Match.PopulationLimit);
        }

        /// <summary><c>can_gather</c>: neznámá surovina i pole u jednotky, která není stavitel, jsou chyba dat.</summary>
        [Fact]
        public void CanGather_IsValidated()
        {
            using (var fixture = new DataFixture())
            {
                fixture.Edit("races/elves/units/elves_builder.json", root => root["can_gather"] = new JsonArray("mithril"));
                fixture.AssertError("elves_builder", "can_gather", "mithril");
            }

            using (var fixture = new DataFixture())
            {
                fixture.Edit("races/elves/units/elves_warrior.json", root => root["can_gather"] = new JsonArray("wood"));
                fixture.AssertError("elves_warrior", "can_gather");
            }
        }

        // ------------------------------------------------------------------
        // Determinismus a snapshot
        // ------------------------------------------------------------------

        /// <summary>
        /// Uložení s rozpracovanou frontou, s hotovou jednotkou čekající na výstup
        /// a s nastaveným bodem shromáždění: hash se nezmění a obnovená hra
        /// pokračuje bit po bitu stejně (stejný hash v každém kontrolním kroku).
        /// </summary>
        [Theory]
        [InlineData("progress")]
        [InlineData("blocked")]
        [InlineData("rally")]
        public void Snapshot_WithQueueBlockedExitAndRally_ContinuesIdentically(string saveAt)
        {
            Simulation simulation = BusyProduction(seed: 5, out Building main, out Building barracks);
            Func<bool> condition = saveAt switch
            {
                "progress" => () => main.ProductionProgress > 40 && main.ProductionQueue.Count > 1,
                "blocked" => () => barracks.Hold == ProductionHold.NoExit,
                _ => () => simulation.World.Entities.Any(e => e.HasMoveTarget && e.ArrivalGroupId == barracks.RallyArrivalGroup),
            };
            simulation.RunUntil(condition, 1500, "stav " + saveAt);

            World loaded = BuildingTests.RoundTrip(simulation.World);
            Assert.Equal(simulation.World.ComputeHash(), loaded.ComputeHash());
            var restored = new Simulation(loaded);
            for (int tick = 0; tick < 1200; tick++)
            {
                simulation.Run(1);
                restored.Run(1);
                if (simulation.TryGetDesyncCheckHash(out ulong expected))
                {
                    Assert.True(restored.TryGetDesyncCheckHash(out ulong actual));
                    Assert.Equal(expected, actual);
                }
            }

            Assert.Equal(simulation.World.ComputeHash(), restored.World.ComputeHash());
            Assert.True(simulation.World.Entities.Count > 9);
        }

        /// <summary>
        /// DETERMINISMUS: dvě simulace se stejným seedem a příkazy (výroba ve dvou
        /// budovách, bod na zemi i na ložisku, zablokovaný výstup, zrušení) mají po
        /// 1 500 krocích v každém kontrolním kroku stejný hash.
        /// </summary>
        [Fact]
        public void Production_IsDeterministic()
        {
            Simulation a = BusyProduction(seed: 9, out _, out _);
            Simulation b = BusyProduction(seed: 9, out _, out _);
            for (int tick = 0; tick < 1500; tick++)
            {
                a.Run(1);
                b.Run(1);
                if (a.TryGetDesyncCheckHash(out ulong hashA))
                {
                    Assert.True(b.TryGetDesyncCheckHash(out ulong hashB));
                    Assert.Equal(hashA, hashB);
                }
            }

            Assert.True(a.World.Entities.Count > 9);
        }

        // ------------------------------------------------------------------
        // Pomůcky
        // ------------------------------------------------------------------

        /// <summary>
        /// Rušná výroba: hlavní budova vyrábí stavitele s bodem na zlatém dole,
        /// kasárna (zprava a zespodu obklopená bojovníky, zleva skála) lukostřelce
        /// s bodem na zemi; po čase jeden bojovník odejde a uvolní výstup.
        /// </summary>
        private static Simulation BusyProduction(ulong seed, out Building main, out Building barracks)
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("gold_mine_large 40 40");
            map.Terrain = (x, y) => x == 59 && y >= 49 && y <= 53 ? '#' : '.';
            for (int x = 60; x <= 63; x++)
            {
                map.Deposits.Add("tree " + x + " 49");
            }

            Simulation simulation = EconomyWorld.Create(map, seed, "high", new PlayerSetup(0, "elves"), new PlayerSetup(1, "undead"));
            World world = simulation.World;
            main = world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            barracks = world.CreateBuilding(0, BarracksDef, BarracksOrigin);
            var guards = new List<Entity>();
            foreach (TileCoord tile in new[] { new TileCoord(63, 50), new TileCoord(63, 51), new TileCoord(63, 52), new TileCoord(63, 53), new TileCoord(60, 53), new TileCoord(61, 53), new TileCoord(62, 53) })
            {
                guards.Add(world.CreateUnit(0, WarriorDef, tile.Center));
            }

            EntityId mainId = main.Id;
            EntityId barracksId = barracks.Id;
            EntityId mineId = world.Deposits[0].Id;
            var commands = new List<Command>
            {
                new SetRallyPointCommand(0, 0, mainId, mineId),
                new SetRallyPointCommand(0, 0, barracksId, new TileCoord(80, 60).Center),
            };
            for (int i = 0; i < 4; i++)
            {
                commands.Add(new ProduceUnitCommand(0, 0, mainId, BuilderDef.Id));
            }

            commands.Add(new ProduceUnitCommand(0, 0, barracksId, ArcherDef.Id));
            commands.Add(new ProduceUnitCommand(0, 0, barracksId, ArcherDef.Id));
            simulation.Step(commands);

            // Zrušení poslední položky a uvolnění výstupu kasáren po čase.
            simulation.Run(20);
            int lastItem = main.ProductionQueue[main.ProductionQueue.Count - 1].Id;
            simulation.Order(tick => new CancelProductionCommand(0, tick, mainId, lastItem));
            simulation.Run(ArcherDef.BuildTime + 50);
            EntityId leaving = guards[5].Id;
            simulation.Order(tick => new MoveCommand(0, tick, leaving, new TileCoord(61, 75).Center));
            return simulation;
        }

        /// <summary>Zápas s vysokými startovními surovinami (elfové proti nemrtvým).</summary>
        private static Simulation Match(MapTextBuilder map)
        {
            return EconomyWorld.Create(map, 1, "high", new PlayerSetup(0, "elves"), new PlayerSetup(1, "undead"));
        }

        /// <summary>Vytvoří hráči 0 <paramref name="count"/> bojovníků daleko od budov (doplnění populace).</summary>
        private static void FillPopulation(World world, int count)
        {
            for (int i = 0; i < count; i++)
            {
                world.CreateUnit(0, WarriorDef, new TileCoord(70 + (2 * (i % 25)), 80 + (2 * (i / 25))).Center);
            }
        }

        /// <summary>Zásoby hráče 0 v pořadí sady rasy.</summary>
        private static int[] Stock(World world) => world.GetResources(0).Amounts.ToArray();

        /// <summary>Zásoby po přičtení <paramref name="times"/> × ceny (záporné = odečtení).</summary>
        private static int[] Expected(int[] before, IReadOnlyList<ResourceAmount> cost, int times)
        {
            int[] result = (int[])before.Clone();
            IReadOnlyList<string> ids = Data.GetRace("elves").Resources;
            foreach (ResourceAmount item in cost)
            {
                int index = ids.ToList().IndexOf(item.ResourceId);
                result[index] += item.Amount * times;
            }

            return result;
        }
    }
}
