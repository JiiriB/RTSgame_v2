using System;
using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Tvrdý strop čekání 2 minuty (pravidlo 4.9a, CLAUDE.md sekce Pohyb):
    /// žádné čekání kvůli spojencům nesmí trvat věčně – ale jednotky zablokované
    /// nepřítelem dál tlačí a rozkaz nevzdávají (pravidlo 3.4).
    /// </summary>
    /// <remarks>
    /// Scéna: mapa 128 × 128, skalní stěna x 40–80 s jedinou chodbou širokou
    /// 3 dlaždice (y 62–64). Na konci chodby (x = 62) stojí sloupec nepřátel
    /// a chodbu úplně zavírá. Skupina hráče 0 jde chodbou doprava a u nepřátel
    /// se zasekne napořád – vytváří tak „věčné“ čekání pro své spojence.
    /// </remarks>
    public class WaitCapTests
    {
        /// <summary>Strop 4.9a v krocích (2 min při 10 krocích za sekundu, CLAUDE.md).</summary>
        private const int HardCapTicks = 1200;

        /// <summary>Kontrola „ještě čeká“ – kousek před vypršením stropu.</summary>
        private const int BeforeCapTick = 1100;

        /// <summary>Kontrola „už nečeká“ – po vypršení stropu (+ rezerva na rozjezd scény).</summary>
        private const int AfterCapTick = 1300;

        /// <summary>Konec scény.</summary>
        private const int EndTick = 1500;

        private const int Size = 128;
        private const int WallStart = 40;
        private const int WallEnd = 80;
        private const int CorridorTop = 62;
        private const int CorridorWidth = 3;

        /// <summary>Sloupec nepřátel zavírající chodbu.</summary>
        private const int EnemyColumn = 62;

        private const int Player = 0;
        private const int Enemy = 1;

        private static readonly IReadOnlyList<Command> NoCommands = Array.Empty<Command>();

        private static readonly Lazy<Map> CorridorMap = new Lazy<Map>(() => TestMaps.Parse(
            new MapTextBuilder(Size, Size)
            {
                Terrain = (x, y) => x >= WallStart && x <= WallEnd && (y < CorridorTop || y >= CorridorTop + CorridorWidth) ? '#' : '.',
                Surface = null,
            }.Build()));

        private static UnitDef Warrior => TestMaps.Data.GetUnit("elves_warrior");

        /// <summary>Cíl skupiny – za nepřáteli (nedosažitelný, dokud tam stojí).</summary>
        private static FixVec2 EastTarget => new TileCoord(100, CorridorTop + 1).Center;

        /// <summary>Cíl pozdějšího rozkazu – zpět chodbou doleva.</summary>
        private static FixVec2 WestTarget => new TileCoord(20, CorridorTop + 1).Center;

        /// <summary>
        /// Pravidlo B + 4.9a: tři jednotky s POZDĚJŠÍM rozkazem stojí v chodbě mezi
        /// skupinou s dřívějším rozkazem a nepřáteli a mají jít doleva – proti
        /// skupině. Dávají přednost, ale couvnout nemají kam (za nimi jsou
        /// nepřátelé) a skupina s předností se nikam nepohne. Ověřuje:
        /// 1) před vypršením stropu jednotky pořád čekají a rozkaz nevzdaly
        ///    (strop není kratší, než má být);
        /// 2) po vypršení stropu už žádná nečeká – aspoň jedna rozkaz vzdala
        ///    a zůstala stát daleko od cíle (pak jako stojící uhýbá podle 3.4);
        /// 3) skupina s předností, zablokovaná nepřáteli, rozkaz NEVZDALA ani po
        ///    stropu – ani její zadní jednotky, které čekají ve frontě za vlastními
        ///    spoluhráči (pravidlo 3.4: zablokovaná skupina tlačí dál).
        ///
        /// Proč je to důležité: bez stropu by jednotky dávající přednost čekaly
        /// navždy (hráč by viděl „zamrzlé“ jednotky); s příliš obecným stropem by
        /// zase skupina tlačící do nepřátel po 2 minutách sama od sebe přestala.
        /// </summary>
        [Fact]
        public void GivingWay_EndsAfterHardCap_ButEnemyBlockedGroupKeepsPushing()
        {
            var simulation = new Simulation(2, CorridorMap.Value, new[] { 0, 1 });
            World world = simulation.World;
            List<Entity> enemies = SpawnEnemyColumn(world);
            List<Entity> group = SpawnGroup(world);
            var late = new List<Entity>();
            for (int y = CorridorTop; y < CorridorTop + CorridorWidth; y++)
            {
                late.Add(world.CreateUnit(Player, Warrior, new TileCoord(58, y).Center));
            }

            // Oba rozkazy ve stejném kroku: skupina dostane menší MoveOrderId (přednost).
            simulation.Step(new Command[]
            {
                new MoveCommand(Player, 0, Ids(group), EastTarget),
                new MoveCommand(Player, 0, Ids(late), WestTarget),
            });

            bool anyGivingWayBeforeCap = false;
            for (int tick = 1; tick < EndTick; tick++)
            {
                simulation.Step(NoCommands);
                if (tick == BeforeCapTick)
                {
                    foreach (Entity unit in late)
                    {
                        Assert.True(unit.HasMoveTarget || FixVec2.Distance(unit.Position, WestTarget) < Fix.FromInt(4), $"Krok {tick}: {unit.Id} vzdala rozkaz před vypršením stropu 4.9a.");
                        anyGivingWayBeforeCap |= unit.GivingWayTo != 0;
                    }
                }

                if (tick == AfterCapTick)
                {
                    foreach (Entity unit in late)
                    {
                        Assert.True(unit.GivingWayTo == 0, $"Krok {tick}: {unit.Id} dává přednost i po vypršení stropu 4.9a ({HardCapTicks} kroků).");
                    }
                }
            }

            Assert.True(anyGivingWayBeforeCap, "Žádná pozdější jednotka nedávala přednost – scénář nic netestuje.");
            Assert.Contains(late, unit => !unit.HasMoveTarget && FixVec2.Distance(unit.Position, WestTarget) > Fix.FromInt(10));

            foreach (Entity unit in group)
            {
                Assert.True(unit.HasMoveTarget, $"Jednotka skupiny {unit.Id} vzdala rozkaz, i když ji blokují nepřátelé (má tlačit dál).");
                Assert.True(unit.Position.X < Fix.FromInt(EnemyColumn), $"Jednotka skupiny {unit.Id} prošla nepřáteli: {unit.Position}.");
            }

            AssertEnemiesStayed(enemies);
        }

        /// <summary>
        /// Pravidlo 4.9a pro stanoviště: stojící spojenec těsně před nepřáteli
        /// uhne procházející skupině, která se pak o nepřátele zasekne napořád –
        /// a zůstane mu „pod nohama“. Ověřuje:
        /// 1) při čekání na procházející se pojistka návratu 4.9 (10 s) nespotřebuje –
        ///    jednotka má stanoviště i po víc než minutě čekání;
        /// 2) po tvrdém stropu 2 minuty stanoviště zapomene (nové stanoviště =
        ///    aktuální pozice) – nečeká donekonečna;
        /// 3) skupina zablokovaná nepřáteli rozkaz nevzdala.
        ///
        /// Proč je to důležité: čekání na průchod je normální (skupina chodbou
        /// prochází i desítky sekund), ale skupina, která se zasekne, nesmí
        /// uhnutého spojence držet v „čekání na návrat“ věčně.
        /// </summary>
        [Fact]
        public void DisplacedUnit_BesideStalledGroup_ForgetsHomeAfterHardCap()
        {
            var simulation = new Simulation(3, CorridorMap.Value, new[] { 0, 1 });
            World world = simulation.World;
            List<Entity> enemies = SpawnEnemyColumn(world);
            Entity standing = world.CreateUnit(Player, Warrior, new TileCoord(59, CorridorTop + 1).Center);
            List<Entity> group = SpawnGroup(world);

            simulation.Step(new Command[] { new MoveCommand(Player, 0, Ids(group), EastTarget) });
            bool hadHome = false;
            for (int tick = 1; tick < EndTick; tick++)
            {
                simulation.Step(NoCommands);
                hadHome |= standing.HasHome;
                if (tick == BeforeCapTick)
                {
                    Assert.True(standing.HasHome, $"Krok {tick}: uhnutá jednotka zapomněla stanoviště dřív, než vypršel strop 4.9a.");
                }

                if (tick == AfterCapTick)
                {
                    Assert.False(standing.HasHome, $"Krok {tick}: uhnutá jednotka čeká na návrat i po vypršení stropu 4.9a ({HardCapTicks} kroků).");
                }
            }

            Assert.True(hadHome, "Stojící jednotka vůbec neuhnula – scénář nic netestuje.");
            Assert.False(standing.HasMoveTarget);
            foreach (Entity unit in group)
            {
                Assert.True(unit.HasMoveTarget, $"Jednotka skupiny {unit.Id} vzdala rozkaz, i když ji blokují nepřátelé.");
            }

            AssertEnemiesStayed(enemies);
        }

        /// <summary>Sloupec stojících nepřátel přes celou šířku chodby.</summary>
        private static List<Entity> SpawnEnemyColumn(World world)
        {
            var enemies = new List<Entity>();
            for (int y = CorridorTop; y < CorridorTop + CorridorWidth; y++)
            {
                // Figurína bez souboje (úkol 5.1): test ověřuje pravidla pohybu, ne boj.
                enemies.Add(world.CreatePassiveUnit(Enemy, Warrior, new TileCoord(EnemyColumn, y).Center));
            }

            return enemies;
        }

        /// <summary>Skupina 6 bojovníků v chodbě (dva sloupce x 50–51).</summary>
        private static List<Entity> SpawnGroup(World world)
        {
            var group = new List<Entity>();
            for (int x = 50; x <= 51; x++)
            {
                for (int y = CorridorTop; y < CorridorTop + CorridorWidth; y++)
                {
                    group.Add(world.CreateUnit(Player, Warrior, new TileCoord(x, y).Center));
                }
            }

            return group;
        }

        /// <summary>Stojící nepřátelé se nesmí nikam posunout (blokují tvrdě).</summary>
        private static void AssertEnemiesStayed(List<Entity> enemies)
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                Assert.Equal(new TileCoord(EnemyColumn, CorridorTop + i).Center, enemies[i].Position);
            }
        }

        private static EntityId[] Ids(List<Entity> units)
        {
            var ids = new EntityId[units.Count];
            for (int i = 0; i < units.Count; i++)
            {
                ids[i] = units[i].Id;
            }

            return ids;
        }
    }
}
