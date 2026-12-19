using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Souboj a zápas (úkol 5.1): životy rozestavěné budovy, prohra hráče a konec
    /// zápasu (i týmový), determinismus a uložení hry uprostřed boje.
    /// </summary>
    public class CombatMatchTests
    {
        private static readonly IReadOnlyList<Command> NoCommands = new List<Command>();

        /// <summary>
        /// Životy rozestavěné budovy (rozhodnuto 12/2026): základy nejdou napadnout
        /// (nepřítel o nich neví, příkaz se odmítne); po zablokování plochy má budova
        /// 10 % max_hp a životy rostou úměrně odvedené práci přesně podle vzorce
        /// <c>start + (max − start) × práce / potřebná práce</c>, hotová má 100 %.
        /// Proč: rychle založená stavba nesmí sloužit jako hradba s plnými životy.
        /// </summary>
        [Fact]
        public void ConstructionHp_StartsAtTenPercent_AndGrowsWithProgress()
        {
            Simulation simulation = CombatWorld.CreateWith("high", 1, 0, 1);
            World world = simulation.World;
            Entity builder = world.Spawn(0, "elves_builder", 30, 30);
            Entity watcher = world.Spawn(1, "undead_builder", 34, 36);
            var site = new TileCoord(32, 30);
            simulation.Order(tick => new BuildCommand(0, tick, builder.Id, "elves_barracks", site));

            Building? building = null;
            simulation.RunUntil(() => (building = world.Buildings.FirstOrDefault(b => b.OwnerId == 0)) != null, 200, "základy");
            if (building!.State == BuildingState.Foundation)
            {
                Assert.Equal(0, building.GetHp(world.Map.Combat));
                Assert.False(new AttackCommand(1, world.CurrentTick, watcher.Id, building.Id).IsValid(world));
            }

            simulation.RunUntil(() => building.State != BuildingState.Foundation, 200, "stavba blokuje plochu");
            const int MaxHp = 1500;
            const int StartHp = MaxHp * 10 / 100;
            int previous = 0;
            simulation.RunUntil(() =>
            {
                int expected = building.IsComplete ? MaxHp : StartHp + ((MaxHp - StartHp) * building.BuildProgress / building.RequiredWork);
                int hp = building.GetHp(world.Map.Combat);
                Assert.Equal(expected, hp);
                Assert.True(hp >= previous, "Životy stavby klesly bez poškození.");
                Assert.True(hp >= StartHp);
                previous = hp;
                return building.IsComplete;
            }, 3000, "dokončení");

            Assert.Equal(MaxHp, building.GetHp(world.Map.Combat));
            Assert.True(new AttackCommand(1, world.CurrentTick, watcher.Id, building.Id).IsValid(world));
        }

        /// <summary>
        /// Týmová hra 2v2: hráč, který přijde o všechny budovy, prohraje a jeho
        /// jednotky zmizí, ale tým hraje dál. Až prohraje i spoluhráč, zápas končí
        /// a vyhrává druhý tým; každý hráč dostane hlášku o výsledku.
        /// </summary>
        [Fact]
        public void TeamGame_EndsWhenWholeTeamIsDefeated()
        {
            Simulation simulation = CombatWorld.Create(1, 0, 1, 0, 1);
            World world = simulation.World;
            var mains = new List<Building>();
            for (int player = 0; player < 4; player++)
            {
                string main = player % 2 == 0 ? "elves_main_building" : "undead_main_building";
                mains.Add(world.Place(player, main, 10 + (player * 25), 60));
                world.Spawn(player, player % 2 == 0 ? "elves_builder" : "undead_builder", 12 + (player * 25), 70);
            }

            simulation.Run(1);
            world.DestroyBuilding(mains[1].Id);
            simulation.Step(NoCommands);
            Assert.True(world.IsDefeated(1));
            Assert.DoesNotContain(world.Entities, e => e.OwnerId == 1);
            Assert.False(world.IsMatchOver);
            Assert.Equal(World.NoTeam, world.WinningTeam);
            Assert.Equal(4, world.Notifications.Count(n => n.Kind == NotificationKind.PlayerDefeated));

            world.DestroyBuilding(mains[3].Id);
            simulation.Step(NoCommands);
            Assert.True(world.IsDefeated(3));
            Assert.True(world.IsMatchOver);
            Assert.Equal(0, world.WinningTeam);
            foreach (int player in new[] { 0, 2 })
            {
                Assert.Contains(world.Notifications, n => n.PlayerId == player && n.Kind == NotificationKind.MatchWon);
            }

            foreach (int player in new[] { 1, 3 })
            {
                Assert.Contains(world.Notifications, n => n.PlayerId == player && n.Kind == NotificationKind.MatchLost);
            }

            Assert.False(world.IsDefeated(0));
            Assert.False(world.IsDefeated(2));
        }

        /// <summary>
        /// Základy se počítají jako budova (rozhodnuto 12/2026): hráč, kterému zbyly
        /// jen základy, ještě neprohrál. Prohraje, až zruší i je.
        /// </summary>
        [Fact]
        public void Foundation_CountsAsBuilding_ForDefeat()
        {
            Simulation simulation = CombatWorld.CreateWith("high", 1, 0, 1);
            World world = simulation.World;
            Building main = world.Place(0, "elves_main_building", 4, 4);
            world.Place(1, "undead_main_building", 100, 100);
            Entity builder = world.Spawn(0, "elves_builder", 30, 30);
            var site = new TileCoord(40, 30);
            simulation.Order(tick => new BuildCommand(0, tick, builder.Id, "elves_barracks", site));
            simulation.RunUntil(() => world.Buildings.Count(b => b.OwnerId == 0) == 2, 300, "základy");

            world.DestroyBuilding(main.Id);
            simulation.Run(5);
            Assert.False(world.IsDefeated(0));
            Assert.True(world.IsAlive(builder));

            simulation.Order(tick => new CancelBuildCommand(0, tick, "elves_barracks", site));
            Assert.True(world.IsDefeated(0));
            Assert.False(world.IsAlive(builder));
            Assert.True(world.IsMatchOver);
            Assert.Equal(1, world.WinningTeam);
        }

        /// <summary>
        /// Hráči, kteří nikdy budovu neměli (testy pohybu a těžby), neprohrávají
        /// a zápas bez budov nekončí.
        /// </summary>
        [Fact]
        public void PlayersWithoutBuildings_AreNeverDefeated()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            world.Spawn(0, "elves_builder", 20, 20);
            world.Spawn(1, "undead_builder", 100, 100);
            simulation.Run(20);
            Assert.False(world.IsDefeated(0));
            Assert.False(world.IsDefeated(1));
            Assert.False(world.IsMatchOver);
            Assert.Equal(2, world.Entities.Count);
        }

        /// <summary>
        /// TEST DETERMINISMU SOUBOJE: dvě simulace se stejným seedem a příkazy
        /// (dvě armády se srazí, část jednotek útočí na hlavní budovu) mají po celých
        /// 1 200 kroků stejný hash v každém kroku. Boj musí opravdu proběhnout
        /// (jednotky umírají), jinak test nic neověřuje.
        /// </summary>
        [Fact]
        public void Battle_IsDeterministic()
        {
            Simulation first = CreateBattle(out List<Command> orders);
            Simulation second = CreateBattle(out _);
            int startCount = first.World.Entities.Count;

            for (int tick = 0; tick < 1200; tick++)
            {
                IReadOnlyList<Command> commands = tick == 0 ? orders : NoCommands;
                first.Step(commands);
                second.Step(commands);
                Assert.Equal(first.World.ComputeHash(), second.World.ComputeHash());
            }

            Assert.True(first.World.Entities.Count < startCount - 10, "V bitvě skoro nikdo nezemřel – test nic neověřuje.");
        }

        /// <summary>
        /// Uložení hry UPROSTŘED BOJE (cíle, cooldowny, hlídaná místa, poškození
        /// budovy, pronásledování): hash po načtení je stejný a obě simulace pak
        /// běží 600 kroků naprosto stejně (CLAUDE.md: každý nový systém musí projít
        /// testem snapshotu).
        /// </summary>
        [Fact]
        public void Snapshot_MidBattle_RestoresAndContinuesIdentically()
        {
            Simulation original = CreateBattle(out List<Command> orders);
            original.Step(orders);
            for (int tick = 1; tick < 180; tick++)
            {
                original.Step(NoCommands);
            }

            Assert.Contains(original.World.Entities, e => e.Combatant!.HasTarget);
            Assert.Contains(original.World.Entities, e => e.Combatant!.Hp < Fix.FromInt(e.UnitType!.MaxHp));

            var loaded = new Simulation(CombatSnapshot.RoundTrip(original.World));
            Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());
            for (int tick = 0; tick < 600; tick++)
            {
                original.Step(NoCommands);
                loaded.Step(NoCommands);
                Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());
            }
        }

        /// <summary>
        /// Bitva: elfové (bojovníci + střelci) proti nemrtvým (bojovníci + střelci),
        /// obě armády dostanou rozkaz jít doprostřed (po příchodu se do sebe pustí
        /// samy) a 5 elfích nájezdníků dojde k hlavní budově nemrtvých – po příchodu
        /// ji sami napadnou (automatický útok: v dohledu není žádná jednotka).
        /// </summary>
        private static Simulation CreateBattle(out List<Command> orders)
        {
            Simulation simulation = CombatWorld.Create(7);
            World world = simulation.World;
            world.Place(0, "elves_main_building", 4, 4);
            world.Place(1, "undead_main_building", 70, 40);
            var elves = new List<EntityId>();
            var raiders = new List<EntityId>();
            var undead = new List<EntityId>();
            for (int i = 0; i < 20; i++)
            {
                elves.Add(world.Spawn(0, i % 2 == 0 ? "elves_warrior" : "elves_archer", 40 + (i % 4), 50 + (i / 4)).Id);
                undead.Add(world.Spawn(1, i % 3 == 0 ? "undead_archer" : "undead_warrior", 60 + (i % 4), 50 + (i / 4)).Id);
            }

            for (int i = 0; i < 5; i++)
            {
                raiders.Add(world.Spawn(0, "elves_warrior", 66 + i, 36).Id);
            }

            orders = new List<Command>
            {
                new MoveCommand(0, 0, elves, new TileCoord(51, 52).Center),
                new MoveCommand(1, 0, undead, new TileCoord(53, 52).Center),
                new MoveCommand(0, 0, raiders, new TileCoord(68, 38).Center),
            };

            return simulation;
        }
    }
}
