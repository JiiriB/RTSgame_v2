using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Těžba (úkol 4.2, CLAUDE.md „Ekonomika“): stavitel těží ze sousední
    /// dlaždice, nese nejvýš <c>carry_capacity</c>, surovina se přičte až
    /// ve skladu; <c>max_workers</c>; vyčerpání; hledání dalšího ložiska
    /// podle znalosti týmu; voda; průchod armády; determinismus.
    /// </summary>
    public class GatheringTests
    {
        /// <summary>Levý horní roh hlavní budovy hráče 0 ve většině scénářů.</summary>
        private static readonly TileCoord MainOrigin = new TileCoord(30, 48);

        private static GameData Data => TestMaps.Data;

        private static int Capacity => EconomyWorld.ElfBuilder.CarryCapacity;

        /// <summary>
        /// Základ: stavitel donese PŘESNĚ <c>carry_capacity</c>; zásoba ložiska
        /// klesne o tolik, kolik hráč dostal. Dokud náklad nese, hráč ho nemá –
        /// surovina se přičte až po donesení do skladu.
        /// </summary>
        [Fact]
        public void Builder_DeliversExactlyCarryCapacity_OnlyAtStorage()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("gold_mine_large 45 48");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(40, 49);
            ResourceDeposit mine = world.Deposits[0];
            int start = world.Stock("wealth");

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, mine.Id));
            bool sawLoadedTrip = false;
            simulation.RunUntil(
                () =>
                {
                    Gatherer g = builder.Gatherer!;
                    if (g.Phase == GatherPhase.ToStorage && g.CarriedAmount == Capacity)
                    {
                        sawLoadedTrip = true;
                        Assert.Equal(start, world.Stock("wealth"));
                    }

                    return world.Stock("wealth") != start;
                },
                600,
                "první odevzdání");

            Assert.True(sawLoadedTrip);
            Assert.Equal(start + Capacity, world.Stock("wealth"));
            Assert.Equal(mine.Type.Amount - Capacity, mine.Amount);
            Assert.Equal(0, builder.Gatherer!.CarriedAmount);
            Assert.Equal(GatherPhase.ToDeposit, builder.Gatherer.Phase);
        }

        /// <summary>
        /// Rychlost těžby = <c>gather_rate</c> × <c>gather_multiplier</c>: dřevo
        /// (4/5) trvá 5/4 a dračí sklo (1/2) dvakrát déle než zlato (1). Měří se
        /// počet kroků od začátku těžby do plného nákladu (stavitel už stojí u ložiska).
        /// </summary>
        [Fact]
        public void GatherSpeed_FollowsMultiplier()
        {
            int gold = TicksToFill("gold_mine_small");
            int wood = TicksToFill("tree");
            int glass = TicksToFill("dragonglass_crystal");

            foreach ((string type, int ticks) in new[] { ("gold_mine_small", gold), ("tree", wood), ("dragonglass_crystal", glass) })
            {
                // Přesný počet podle fixed-point výpočtu: ⌈kapacita / (rychlost × násobič)⌉.
                Fix perTick = EconomyWorld.ElfBuilder.GatherRate * Data.GetDepositType(type).GatherMultiplier;
                long expected = ((Capacity * Fix.One.Raw) + perTick.Raw - 1) / perTick.Raw;
                Assert.Equal(expected, ticks);
            }

            // Poměry nezávisle na zaokrouhlení (tolerance 2 %).
            Assert.InRange(wood * 100, gold * 125 * 98 / 100, gold * 125 * 102 / 100);
            Assert.InRange(glass * 100, gold * 200 * 98 / 100, gold * 200 * 102 / 100);
        }

        /// <summary>
        /// <c>max_workers</c> u stromu = 1: ze tří stavitelů těží jeden, další
        /// dva čekají (jiný strom v dohledu není). V žádném kroku netěží dva naráz.
        /// </summary>
        [Fact]
        public void Tree_AllowsOneWorker_OthersWait()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 50 50 1000");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity[] builders = { world.Builder(53, 48), world.Builder(53, 50), world.Builder(53, 52) };
            EntityId tree = world.Deposits[0].Id;

            simulation.Order(tick => new GatherCommand(0, tick, builders.Select(b => b.Id).ToList(), tree));
            Assert.Equal(1, builders.Count(b => b.Gatherer!.HoldsSlot));
            Assert.Equal(2, builders.Count(b => b.Gatherer!.Phase == GatherPhase.WaitingForSlot));

            for (int tick = 0; tick < 600; tick++)
            {
                simulation.Run(1);
                Assert.True(builders.Count(b => b.Gatherer!.HoldsSlot) <= 1);
                Assert.True(builders.All(b => b.Gatherer!.Phase != GatherPhase.Idle));
            }

            Assert.True(world.Stock("wood") > Data.GetRace("elves").GetStartingAmount("wood"));
        }

        /// <summary>
        /// Plný strom, jiný strom v dohledu: druhý stavitel jde k němu, třetí
        /// (další strom už není) čeká. Kdo dřív (nižší ID), ten dřív.
        /// </summary>
        [Fact]
        public void FullTree_SendsBuilderToAnotherTreeInSight()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 50 50 1000");
            map.Deposits.Add("tree 55 50 1000");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity[] builders = { world.Builder(52, 48), world.Builder(52, 50), world.Builder(52, 52) };

            simulation.Order(tick => new GatherCommand(0, tick, builders.Select(b => b.Id).ToList(), world.Deposits[0].Id));
            Assert.Equal(world.Deposits[0].Id, builders[0].Gatherer!.DepositId);
            Assert.True(builders[0].Gatherer!.HoldsSlot);
            Assert.Equal(world.Deposits[1].Id, builders[1].Gatherer!.DepositId);
            Assert.True(builders[1].Gatherer!.HoldsSlot);
            Assert.Equal(GatherPhase.WaitingForSlot, builders[2].Gatherer!.Phase);
        }

        /// <summary>
        /// Velký důl (<c>max_workers</c> 5): z šesti stavitelů těží pět, každý
        /// z vlastní sousední dlaždice; šestý čeká. S druhým dolem v dohledu jde
        /// šestý tam.
        /// </summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LargeMine_AllowsFiveWorkers(bool secondMineInSight)
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("gold_mine_large 50 50");
            if (secondMineInSight)
            {
                map.Deposits.Add("gold_mine_large 50 56"); // v dohledu šestého stavitele (46, 53)
            }

            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            var builders = new List<Entity>();
            for (int i = 0; i < 6; i++)
            {
                builders.Add(world.Builder(46, 48 + i));
            }

            simulation.Order(tick => new GatherCommand(0, tick, builders.Select(b => b.Id).ToList(), world.Deposits[0].Id));
            List<Gatherer> atFirst = builders.Select(b => b.Gatherer!).Where(g => g.HoldsSlot && g.DepositId == world.Deposits[0].Id).ToList();
            Assert.Equal(5, atFirst.Count);
            Assert.Equal(5, atFirst.Select(g => g.WorkTile).Distinct().Count());

            Gatherer sixth = builders[5].Gatherer!;
            if (secondMineInSight)
            {
                Assert.True(sixth.HoldsSlot);
                Assert.Equal(world.Deposits[1].Id, sixth.DepositId);
            }
            else
            {
                Assert.Equal(GatherPhase.WaitingForSlot, sixth.Phase);
            }

            // Po celou dobu: u dolu nejvýš 5 rezervací a nejvýš 5 těžících.
            for (int tick = 0; tick < 500; tick++)
            {
                simulation.Run(1);
                Assert.True(builders.Count(b => b.Gatherer!.HoldsSlot && b.Gatherer.DepositId == world.Deposits[0].Id) <= 5);
            }
        }

        /// <summary>
        /// Vyčerpaný strom zmizí a otevře cestu. Tým těžícího to ví hned
        /// (stavitel stojí vedle), nepřítel si strom pamatuje, dokud místo neuvidí.
        /// </summary>
        [Fact]
        public void DepletedTree_Disappears_EnemyLearnsOnlyWhenSeen()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 50 50 5");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(51, 50);
            EntityId tree = world.Deposits[0].Id;

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, tree));
            simulation.RunUntil(() => !world.TryGetDeposit(tree, out _), 200, "strom zmizí");

            Assert.False(world.Obstacles.IsBlocked(50, 50));
            Assert.Null(world.Fog.GetKnowledge(world.TeamOf(0)).Find(tree));
            Assert.Equal(ObstacleLayer.Empty, KnownAt(world, 0, 50, 50));
            Assert.Equal(5, builder.Gatherer!.CarriedAmount);

            // Nepřítel strom zná z mapy a pamatuje si ho, dokud místo neuvidí.
            Assert.NotNull(world.Fog.GetKnowledge(world.TeamOf(1)).Find(tree));
            world.Builder(56, 50, owner: 1);
            simulation.Run(1);
            Assert.Null(world.Fog.GetKnowledge(world.TeamOf(1)).Find(tree));
        }

        /// <summary>
        /// Vyčerpaný velký důl zůstane, dál blokuje a nic z něj nejde získat:
        /// stavitel přestane těžit (jiný důl v dohledu není) a příkaz k těžbě
        /// vyčerpaného dolu se odmítne.
        /// </summary>
        /// <remarks>
        /// Upraveno v úkolu 4.5: dřív stavitel zůstal stát i s nákladem 7. Podle
        /// nového pravidla („Hledání dalšího ložiska“, rozhodnuto 12/2026) náklad
        /// odnese do skladu a čeká u něj – test proto čeká na odevzdání.
        /// </remarks>
        [Fact]
        public void DepletedLargeMine_Remains_AndYieldsNothing()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("gold_mine_large 50 50 7");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(53, 51);
            ResourceDeposit mine = world.Deposits[0];

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, mine.Id));
            int start = world.Stock("wealth");
            simulation.RunUntil(() => mine.IsDepleted, 200, "důl se vyčerpá");
            Assert.Equal(GatherPhase.ToStorage, builder.Gatherer!.Phase);
            simulation.RunUntil(() => builder.Gatherer.Phase == GatherPhase.Idle, 300, "náklad odevzdán");
            simulation.Run(50);

            Assert.True(world.TryGetDeposit(mine.Id, out _));
            Assert.Equal(0, mine.Amount);
            Assert.True(world.Obstacles.IsBlocked(51, 51));
            Assert.Equal(0, builder.Gatherer.CarriedAmount);
            Assert.Equal(start + 7, world.Stock("wealth"));
            Assert.Equal(0, world.Fog.GetKnowledge(world.TeamOf(0)).Find(mine.Id)!.Amount);
            Assert.False(new GatherCommand(0, world.CurrentTick, builder.Id, mine.Id).IsValid(world));
        }

        /// <summary>
        /// Po vyčerpání najde stavitel NEJBLIŽŠÍ ložisko stejné suroviny v dohledu
        /// (strom ve vzdálenosti 3, ne 5) a pokračuje.
        /// </summary>
        [Fact]
        public void AfterDepletion_NearestSameResourceInSight_IsChosen()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 50 50 3");
            map.Deposits.Add("tree 51 55");
            map.Deposits.Add("tree 54 50");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(51, 50);
            EntityId first = world.Deposits[0].Id;

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, first));
            simulation.RunUntil(() => !world.TryGetDeposit(first, out _), 200, "první strom zmizí");
            Assert.Equal(world.Deposits[1].Id, builder.Gatherer!.DepositId); // seznam už bez prvního: [1] = strom 54 50
            Assert.Equal(new TileCoord(54, 50), world.Deposits[1].Origin);
            Assert.True(builder.Gatherer.HoldsSlot);
        }

        /// <summary>
        /// Hranice dohledu: ložisko, jehož dlaždice má střed přesně na kruhu
        /// <c>sight_range</c>, stavitel najde; o dlaždici dál už ne – nemá co
        /// těžit, a tak odnese náklad do skladu (úkol 4.5; dřív zůstal stát na místě).
        /// </summary>
        [Theory]
        [InlineData(0, true)]
        [InlineData(1, false)]
        public void NextDeposit_IsSearchedOnlyWithinSightRange(int beyond, bool found)
        {
            Fix sight = EconomyWorld.ElfBuilder.SightRange;
            Assert.Equal(Fix.Zero, sight - Fix.FromInt(sight.ToIntTruncated())); // test počítá s celým dohledem
            int offset = sight.ToIntTruncated() + beyond;

            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 50 50 3");
            map.Deposits.Add("tree " + (51 + offset) + " 50");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(51, 50);
            EntityId first = world.Deposits[0].Id;
            EntityId second = world.Deposits[1].Id;

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, first));
            simulation.RunUntil(() => !world.TryGetDeposit(first, out _), 200, "první strom zmizí");

            if (found)
            {
                Assert.Equal(second, builder.Gatherer!.DepositId);
                Assert.True(builder.Gatherer.HoldsSlot);
            }
            else
            {
                // Úkol 4.5: místo stání na místě poslední cesta do skladu (bez ložiska).
                Assert.Equal(GatherPhase.ToStorage, builder.Gatherer!.Phase);
                Assert.False(builder.Gatherer.DepositId.IsValid);
            }
        }

        /// <summary>
        /// Ložisko JINÉ suroviny (keř s plody vedle) stavitel dřeva ignoruje.
        /// Úkol 4.5: místo stání odnáší dřevo do skladu (dřív zůstal stát).
        /// </summary>
        [Fact]
        public void NextDeposit_OfOtherResource_IsIgnored()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 50 50 3");
            map.Deposits.Add("berry_bush 53 50");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(51, 50);

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, world.Deposits[0].Id));
            simulation.RunUntil(() => world.Deposits.Count == 1, 200, "strom zmizí");
            Assert.Equal(GatherPhase.ToStorage, builder.Gatherer!.Phase);
            Assert.False(builder.Gatherer.DepositId.IsValid);
            Assert.Equal("wood", builder.Gatherer.CarriedResource);
        }

        /// <summary>
        /// Ložisko, které tým nikdy neviděl (vzniklo v mlze), nejde zadat
        /// příkazem – hráč o něm neví. Známé ložisko (z mapy) v mlze ano.
        /// </summary>
        [Fact]
        public void NeverSeenDeposit_CannotBeOrdered()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 100 30");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            Entity builder = world.Builder(20, 20);
            ResourceDeposit hidden = world.CreateDeposit(Data.GetDepositType("tree"), new TileCoord(100, 60));

            Assert.Null(world.Fog.GetKnowledge(world.TeamOf(0)).Find(hidden.Id));
            Assert.False(new GatherCommand(0, 0, builder.Id, hidden.Id).IsValid(world));
            Assert.True(new GatherCommand(0, 0, builder.Id, world.Deposits[0].Id).IsValid(world));
        }

        /// <summary>
        /// Strom vykácený nepřítelem v mlze: tým ho pořád zná, příkaz platí
        /// a stavitel k němu jde. Až místo uvidí (z dálky dohledu), strom zapomene
        /// a vezme nejbližší jiný strom v dohledu OD MÍSTA, KDE ZJISTIL ZMĚNU –
        /// proto leží druhý strom na straně, ze které stavitel přichází.
        /// Nejde o únik informace – rozhoduje znalost.
        /// </summary>
        [Fact]
        public void DepositCutInFog_IsBelievedUntilSeen()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 100 50");
            map.Deposits.Add("tree 96 52");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(40, 50);
            EntityId cut = world.Deposits[0].Id;
            EntityId other = world.Deposits[1].Id;

            world.RemoveDeposit(cut); // „nepřítel“ strom vykácel – tým 0 to nevidí
            Assert.NotNull(world.Fog.GetKnowledge(world.TeamOf(0)).Find(cut));
            Assert.True(new GatherCommand(0, world.CurrentTick, builder.Id, cut).IsValid(world));

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, cut));
            simulation.Run(10);
            Assert.Equal(cut, builder.Gatherer!.DepositId);
            Assert.Equal(GatherPhase.ToDeposit, builder.Gatherer.Phase);

            simulation.RunUntil(() => builder.Gatherer.DepositId == other, 1500, "stavitel přejde k jinému stromu");
            Assert.Null(world.Fog.GetKnowledge(world.TeamOf(0)).Find(cut));
        }

        /// <summary>
        /// Perly: stavitel je těží z mělké vody (všechny sousední dlaždice jsou
        /// mělčina) i z břehu. Z mělčiny je cyklus pomalejší – pozemní jednotka
        /// se brodí poloviční rychlostí (<c>movement.json</c>).
        /// </summary>
        [Fact]
        public void Pearls_FromShallowWater_AndFromShore_WadingIsSlower()
        {
            const int Deliveries = 3;
            int wading = TicksForPearls(wadeEverywhere: true, Deliveries, out string workTerrain);
            int shore = TicksForPearls(wadeEverywhere: false, Deliveries, out _);

            Assert.Equal("shallow_water", workTerrain);
            Assert.True(wading > shore, "brodění " + wading + " kroků, z břehu " + shore + " kroků");
        }

        /// <summary>Ryby na okraji hluboké vody stavitel vyloví ze sousední dlaždice souše.</summary>
        [Fact]
        public void Fish_AtDeepWaterEdge_AreGatheredFromShore()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Terrain = (x, y) => x >= 70 ? 'W' : '.';
            map.Deposits.Add("fish 70 50");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(60, 50);
            int start = world.Stock("food");

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, world.Deposits[0].Id));
            simulation.RunUntil(() => world.Stock("food") >= start + (2 * Capacity), 1500, "dvě odevzdání ryb");
            Assert.Equal('.', map.Terrain(69, 50));
        }

        /// <summary>
        /// Armáda projde řadou těžících stavitelů: stavitelé uhnou (stojící
        /// spojenci, úkol 3.4), vrátí se a těžba pokračuje – nikdo úkol nevzdá
        /// a dřevo dál přibývá.
        /// </summary>
        [Fact]
        public void ArmyPassesThroughGatherers_GatheringContinues()
        {
            MapTextBuilder map = EconomyWorld.Map();
            for (int y = 40; y < 60; y++)
            {
                map.Deposits.Add("tree 60 " + y + " 1000");
            }

            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, new TileCoord(40, 48));
            var builders = new List<Entity>();
            for (int i = 0; i < 10; i++)
            {
                Entity builder = world.Builder(58, 40 + (2 * i));
                builders.Add(builder);
                simulation.Order(tick => new GatherCommand(0, tick, builder.Id, world.Deposits[2 * i].Id));
            }

            simulation.Run(150);
            var army = new List<EntityId>();
            UnitDef warrior = Data.GetUnit("elves_warrior");
            for (int i = 0; i < 24; i++)
            {
                army.Add(world.CreateUnit(0, warrior, new TileCoord(56 + (i % 4), 24 + (i / 4)).Center).Id);
            }

            int woodBefore = world.Stock("wood");
            simulation.Order(tick => new MoveCommand(0, tick, army, new TileCoord(58, 76).Center));
            simulation.RunUntil(() => army.All(id => !world.GetEntity(id).HasMoveTarget), 1500, "armáda projde");

            Assert.All(army, id => Assert.True(world.GetEntity(id).Position.Y > Fix.FromInt(66)));
            Assert.All(builders, b => Assert.NotEqual(GatherPhase.Idle, b.Gatherer!.Phase));

            int woodAfterPass = world.Stock("wood");
            simulation.Run(400);
            Assert.True(woodAfterPass > woodBefore, "během průchodu se dřevo nosilo dál");
            Assert.True(world.Stock("wood") >= woodAfterPass + (5 * Capacity), "po průchodu těžba pokračuje");
            Assert.All(builders, b => Assert.NotEqual(GatherPhase.Idle, b.Gatherer!.Phase));
        }

        /// <summary>Příkaz k pohybu (i zastavení) těžbu zruší, náklad zůstane stavitelovi.</summary>
        [Fact]
        public void MoveCommand_CancelsGathering_KeepsCargo()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("gold_mine_large 50 50");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(53, 51);

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, world.Deposits[0].Id));
            simulation.RunUntil(() => builder.Gatherer!.CarriedAmount >= 3, 100, "stavitel něco natěží");
            int carried = builder.Gatherer!.CarriedAmount;

            simulation.Order(tick => new MoveCommand(0, tick, builder.Id, new TileCoord(70, 70).Center));
            Assert.Equal(GatherPhase.Idle, builder.Gatherer.Phase);
            Assert.Equal(carried, builder.Gatherer.CarriedAmount);
            simulation.Run(30);
            Assert.Equal(carried, builder.Gatherer.CarriedAmount);
        }

        /// <summary>
        /// Uložení uprostřed cesty se sklizní: snapshot ve chvíli, kdy stavitel
        /// nese náklad do skladu, dá stejný hash a obnovená hra pokračuje
        /// bit po bitu stejně (stejné odevzdání, stejné zásoby).
        /// </summary>
        [Fact]
        public void Snapshot_MidTripWithCargo_ContinuesIdentically()
        {
            Simulation simulation = BusyEconomy(seed: 5);
            Entity builder = simulation.World.Entities.First(e => e.Gatherer != null);
            simulation.RunUntil(() => builder.Gatherer!.Phase == GatherPhase.ToStorage && builder.Gatherer.CarriedAmount > 0, 800, "stavitel nese náklad");

            World loaded = BuildingTests.RoundTrip(simulation.World);
            Assert.Equal(simulation.World.ComputeHash(), loaded.ComputeHash());
            Gatherer copy = loaded.GetEntity(builder.Id).Gatherer!;
            Assert.Equal(builder.Gatherer!.CarriedAmount, copy.CarriedAmount);
            Assert.Equal(builder.Gatherer.StorageId, copy.StorageId);

            var restored = new Simulation(loaded);
            for (int tick = 0; tick < 400; tick++)
            {
                simulation.Run(1);
                restored.Run(1);
                if (simulation.TryGetDesyncCheckHash(out ulong expected))
                {
                    Assert.True(restored.TryGetDesyncCheckHash(out ulong actual));
                    Assert.Equal(expected, actual);
                }
            }

            Assert.Equal(simulation.World.Stock("wealth"), restored.World.Stock("wealth"));
        }

        /// <summary>
        /// DETERMINISMUS: dvě simulace se stejným seedem a příkazy (těžba
        /// několika surovin, plná ložiska, vyčerpání, průchod armády) mají po
        /// 1 200 krocích v každém kontrolním kroku stejný hash.
        /// </summary>
        [Fact]
        public void Gathering_IsDeterministic()
        {
            Simulation a = BusyEconomy(seed: 9);
            Simulation b = BusyEconomy(seed: 9);
            for (int tick = 0; tick < 1200; tick++)
            {
                a.Run(1);
                b.Run(1);
                if (a.TryGetDesyncCheckHash(out ulong hashA))
                {
                    Assert.True(b.TryGetDesyncCheckHash(out ulong hashB));
                    Assert.Equal(hashA, hashB);
                }
            }

            Assert.True(a.World.Stock("wealth") > Data.GetRace("elves").GetStartingAmount("wealth"));
        }

        /// <summary>
        /// Rušná ekonomika pro testy determinismu a snapshotu: hlavní budova,
        /// velký důl (7 stavitelů = plno + čekání), malé stromy, které se vytěží,
        /// keře; nepřítel těží u své budovy.
        /// </summary>
        private static Simulation BusyEconomy(ulong seed)
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("gold_mine_large 45 48");
            map.Deposits.Add("tree 36 40 15");
            map.Deposits.Add("tree 38 40 15");
            map.Deposits.Add("tree 40 40 15");
            map.Deposits.Add("berry_bush 36 58");
            map.Deposits.Add("gold_mine_large 90 90");
            Simulation simulation = EconomyWorld.Create(map, seed);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            world.CreateBuilding(1, Data.GetBuilding("undead_main_building"), new TileCoord(80, 88));

            var miners = new List<EntityId>();
            for (int i = 0; i < 7; i++)
            {
                miners.Add(world.Builder(38 + i, 45).Id);
            }

            Entity lumberjack = world.Builder(36, 43);
            Entity picker = world.Builder(36, 55);
            Entity enemy = world.Builder(86, 92, owner: 1);

            simulation.Step(new List<Command>
            {
                new GatherCommand(0, 0, miners, world.Deposits[0].Id),
                new GatherCommand(0, 0, lumberjack.Id, world.Deposits[1].Id),
                new GatherCommand(0, 0, picker.Id, world.Deposits[4].Id),
                new GatherCommand(1, 0, enemy.Id, world.Deposits[5].Id),
            });
            return simulation;
        }

        /// <summary>Kolik kroků trvá naplnit náklad u ložiska typu <paramref name="typeId"/> (stavitel už stojí u něj).</summary>
        private static int TicksToFill(string typeId)
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add(typeId + " 50 50 1000");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(51, 50);

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, world.Deposits[0].Id));
            if (builder.Gatherer!.CarriedAmount >= Capacity)
            {
                return 1;
            }

            return 1 + simulation.RunUntil(() => builder.Gatherer.CarriedAmount >= Capacity, 1000, "plný náklad " + typeId);
        }

        /// <summary>
        /// Kolik kroků trvá <paramref name="deliveries"/> odevzdání perel ze
        /// stejně vzdáleného naleziště: v mělčině 21 × 21 dlaždic (brodění),
        /// nebo jen na jediné mělké dlaždici u břehu.
        /// </summary>
        private static int TicksForPearls(bool wadeEverywhere, int deliveries, out string workTerrain)
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Terrain = wadeEverywhere
                ? (x, y) => x >= 50 && x <= 70 && y >= 40 && y <= 60 ? '~' : '.'
                : (x, y) => x == 60 && y == 50 ? '~' : '.';
            map.Deposits.Add("pearls 60 50 1000");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(40, 50);
            int start = world.Stock("wealth");
            string terrain = string.Empty;

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, world.Deposits[0].Id));
            int ticks = simulation.RunUntil(
                () =>
                {
                    if (builder.Gatherer!.Phase == GatherPhase.Gathering)
                    {
                        TileCoord tile = TileCoord.FromPosition(builder.Position);
                        terrain = world.Map.GetTerrainType(tile.X, tile.Y).Id;
                    }

                    return world.Stock("wealth") >= start + (deliveries * Capacity);
                },
                3000,
                deliveries + " odevzdání perel");
            workTerrain = terrain;
            return ticks;
        }

        private static int KnownAt(World world, int team, int x, int y)
        {
            KnownObject? known = world.Fog.GetKnowledge(team).Objects.FirstOrDefault(o => o.Covers(new TileCoord(x, y)));
            return known == null ? ObstacleLayer.Empty : known.Id.Value;
        }
    }
}
