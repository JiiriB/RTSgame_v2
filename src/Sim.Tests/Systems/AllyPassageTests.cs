using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Testy průchodu jednotek (úkol 3.4, CLAUDE.md sekce Pohyb): stojící
    /// spojenci propouštějí – uhnou a vrátí se na stanoviště; stojící nepřátelé
    /// průchod blokují.
    /// </summary>
    /// <remarks>
    /// Scéna: mapa 128 × 128, skalní stěna přes celou výšku (x 40–80) s jedinou
    /// chodbou širokou 3 dlaždice (y 62–64). Skupina 12 elfích bojovníků hráče 0
    /// stojí vlevo a jde doprava – jiná cesta než chodbou neexistuje.
    /// </remarks>
    public class AllyPassageTests
    {
        private const int Size = 128;

        /// <summary>Stěna od x = WallStart po x = WallEnd (včetně).</summary>
        private const int WallStart = 40;

        private const int WallEnd = 80;

        /// <summary>Chodba: řádky CorridorTop až CorridorTop + 2.</summary>
        private const int CorridorTop = 62;

        private const int CorridorWidth = 3;

        private const int GroupSize = 12;

        /// <summary>Hráč skupiny a hráč stojících jednotek (spojenec nebo nepřítel podle týmů).</summary>
        private const int Mover = 0;

        private const int Other = 1;

        private static readonly IReadOnlyList<Command> NoCommands = Array.Empty<Command>();

        /// <summary>2v2-like: hráči 0 a 1 ve stejném týmu.</summary>
        private static readonly int[] AlliedTeams = { 0, 0 };

        /// <summary>Hráči 0 a 1 proti sobě.</summary>
        private static readonly int[] EnemyTeams = { 0, 1 };

        private static readonly Lazy<Map> CorridorMap = new Lazy<Map>(() => TestMaps.Parse(
            new MapTextBuilder(Size, Size)
            {
                Terrain = (x, y) => x >= WallStart && x <= WallEnd && (y < CorridorTop || y >= CorridorTop + CorridorWidth) ? '#' : '.',
                Surface = null,
            }.Build()));

        private static FixVec2 Target => new TileCoord(100, CorridorTop + 1).Center;

        private static UnitDef Warrior => TestMaps.Data.GetUnit("elves_warrior");

        /// <summary>
        /// HLAVNÍ TEST (spojenci): skupina projde chodbou PLNOU stojících spojenců
        /// – jedna jednotka na každé dlaždici chodby v délce 31 dlaždic. Ověřuje:
        /// 1) všechny jednotky skupiny dojdou na druhou stranu k cíli,
        /// 2) nikdo nikdy nestojí ve skále (uhýbání nikoho nevytlačí do stěny),
        /// 3) stojící spojenci se po průchodu vrátí na svá stanoviště
        ///    (a nikomu stanoviště nezůstane viset) – kromě těch, které skupina
        ///    odsunula dál, než dovoluje pravidlo 4.8a (30 dlaždic, v datech):
        ///    ti se podle CLAUDE.md nevracejí a zůstanou stát, kde jsou.
        /// Theory: spojenec je jiný hráč ve stejném týmu, nebo vlastní jednotky.
        ///
        /// Úprava (úkol 3.5, rozhodnutí vývojáře 12/2026): chodba je zaplněná
        /// natěsno (průměr jednotky 1, tři vedle sebe v chodbě široké 3), skupina
        /// spojence nemůže obejít, a tak ty z prvních sloupců protlačí až za konec
        /// chodby (35+ dlaždic). Bez výjimky pro 4.8a by test pravidlu odporoval.
        ///
        /// Proč je to důležité: bez propouštění by vlastní armáda stojící
        /// v úzkém průchodu zablokovala posily – hráč by musel ručně
        /// odsouvat jednotky z cesty.
        /// </summary>
        [Theory]
        [InlineData(Other)]
        [InlineData(Mover)]
        public void Group_PassesCorridorFullOfStandingAllies_AndAlliesReturn(int standingOwner)
        {
            var simulation = new Simulation(11, CorridorMap.Value, AlliedTeams);
            List<Entity> group = SpawnGroup(simulation.World);
            List<Entity> standing = FillCorridor(simulation.World, standingOwner, WallStart + 5, WallEnd - 5);
            var homes = new Dictionary<EntityId, FixVec2>();
            foreach (Entity unit in standing)
            {
                homes[unit.Id] = unit.Position;
            }

            simulation.Step(new[] { new MoveCommand(Mover, 0, Ids(group), Target) });
            int sawHomes = 0;
            Fix limit = simulation.World.Map.Movement.MaxReturnDistance;
            var pushedTooFar = new HashSet<EntityId>();
            for (int tick = 0; tick < 3000 && AnyBusy(simulation.World); tick++)
            {
                simulation.Step(NoCommands);
                AssertNobodyOnImpassableTile(simulation.World);
                sawHomes = Math.Max(sawHomes, CountWithHome(standing));
                foreach (Entity unit in standing)
                {
                    if (FixVec2.Distance(unit.Position, homes[unit.Id]) > limit)
                    {
                        pushedTooFar.Add(unit.Id);
                    }
                }
            }

            Assert.False(AnyBusy(simulation.World), "Pohyb ani návraty se neustálily.");
            Assert.True(sawHomes > 0, "Žádný spojenec neuhnul – scénář nic netestuje.");
            foreach (Entity unit in group)
            {
                Assert.True(unit.Position.X > Fix.FromInt(WallEnd + 1), $"Jednotka {unit.Id} neprošla chodbou: {unit.Position}.");
                Assert.True(FixVec2.Distance(unit.Position, Target) < Fix.FromInt(4), $"Jednotka {unit.Id} nedošla k cíli: {unit.Position}.");
            }

            // Návrat: většina spojenců je zpět přesně na stanovišti, nikdo daleko.
            // Odsunutí přes limit 4.8a zůstali stát dál než limit (nevrátili se).
            int returned = 0;
            int checkedUnits = 0;
            foreach (Entity unit in standing)
            {
                Fix offset = FixVec2.Distance(unit.Position, homes[unit.Id]);
                if (pushedTooFar.Contains(unit.Id))
                {
                    Assert.False(unit.HasHome, $"Spojenec {unit.Id} odsunutý přes limit si pamatuje stanoviště.");
                    continue;
                }

                checkedUnits++;
                Assert.True(offset < Fix.One, $"Spojenec {unit.Id} skončil {offset} dlaždice od stanoviště.");
                if (offset <= Fix.FromFraction(1, 16))
                {
                    returned++;
                }
            }

            // Naměřeno (12/2026): 60 z 93 spojenců odsunuto přes limit (všichni
            // skončí před skupinou), 33 se vrací. Aspoň 3 sloupce, ať test návrat opravdu ověřuje.
            Assert.True(checkedUnits >= CorridorWidth * 3, $"Přes limit 4.8a odsunuto {pushedTooFar.Count} z {standing.Count} spojenců – scénář netestuje návrat.");
            Assert.True(pushedTooFar.Count > 0, "Nikdo nebyl odsunut přes limit 4.8a – výjimka v testu je zbytečná.");
            Assert.True(returned * 10 >= checkedUnits * 9, $"Na stanoviště se vrátilo jen {returned} z {checkedUnits} spojenců.");
        }

        /// <summary>
        /// HLAVNÍ TEST (nepřátelé): chodbu zatarasí 3 sloupce stojících nepřátel.
        /// Skupina NEPROJDE – za 600 kroků (60 s) se žádná její jednotka nedostane
        /// za zátaras, nepřátelé se ani nehnou (jdoucí jednotky je neodtlačí)
        /// a skupina rozkaz nevzdala (tlačí dál). Pak nepřátelé odejdou – a
        /// skupina chodbou projde k cíli.
        ///
        /// Proč je to důležité: blokování tělem je taktický prvek (CLAUDE.md).
        /// Kdyby šlo nepřítele odtlačit nebo se protlačit mezerou mezi nimi,
        /// obrana průchodu by neměla smysl.
        /// </summary>
        [Fact]
        public void Group_IsBlockedByStandingEnemies_AndPassesWhenTheyLeave()
        {
            const int BlockFrom = 60;
            const int BlockTo = 62;
            var simulation = new Simulation(12, CorridorMap.Value, EnemyTeams);
            List<Entity> group = SpawnGroup(simulation.World);
            List<Entity> enemies = FillCorridor(simulation.World, Other, BlockFrom, BlockTo);
            var enemyPositions = new List<FixVec2>();
            foreach (Entity enemy in enemies)
            {
                enemyPositions.Add(enemy.Position);
            }

            simulation.Step(new[] { new MoveCommand(Mover, 0, Ids(group), Target) });
            for (int tick = 1; tick < 600; tick++)
            {
                simulation.Step(NoCommands);
                AssertNobodyOnImpassableTile(simulation.World);
                foreach (Entity unit in group)
                {
                    Assert.True(unit.Position.X < Fix.FromInt(BlockFrom), $"Krok {tick}: jednotka {unit.Id} prošla zátarasem: {unit.Position}.");
                }
            }

            for (int i = 0; i < enemies.Count; i++)
            {
                Assert.Equal(enemyPositions[i], enemies[i].Position);
            }

            foreach (Entity unit in group)
            {
                Assert.True(unit.HasMoveTarget, $"Jednotka {unit.Id} rozkaz vzdala, i když měla tlačit dál.");
            }

            // Nepřátelé ustoupí doprava za stěnu – cesta se uvolní.
            simulation.Step(new[] { new MoveCommand(Other, simulation.World.CurrentTick, Ids(enemies), new TileCoord(110, 20).Center) });
            for (int tick = 0; tick < 3000 && AnyBusy(simulation.World); tick++)
            {
                simulation.Step(NoCommands);
                AssertNobodyOnImpassableTile(simulation.World);
            }

            foreach (Entity unit in group)
            {
                Assert.True(FixVec2.Distance(unit.Position, Target) < Fix.FromInt(4), $"Jednotka {unit.Id} po uvolnění cesty nedošla: {unit.Position}.");
            }
        }

        /// <summary>
        /// Rozdíl mezi spojencem a nepřítelem dělá JEN tým: stejná scéna se stejnými
        /// hráči, jednou jako spojenci, jednou jako nepřátelé. Spojenci skupinu
        /// pustí (je za stěnou), nepřátelé ne.
        /// </summary>
        [Fact]
        public void SameScene_OnlyTeamsDecideWhetherGroupPasses()
        {
            Assert.True(GroupGetsThrough(AlliedTeams));
            Assert.False(GroupGetsThrough(EnemyTeams));
        }

        /// <summary>
        /// DETERMINISMUS: průchod plnou chodbou dvakrát se stejným vstupem dá
        /// v každém kroku stejný hash. V polovině se navíc svět uloží a načte
        /// ve chvíli, kdy spojenci mají stanoviště – načtená simulace pokračuje
        /// se stejným hashem (stanoviště a týmy jsou ve stavu).
        ///
        /// Proč je to důležité: uhýbání čte sousedy a směr chůze jiných jednotek –
        /// typické místo, kde se výsledek může začít lišit podle pořadí zpracování.
        /// </summary>
        [Fact]
        public void AllyPassage_IsDeterministic_AndSurvivesSnapshot()
        {
            const int Ticks = 400;
            Simulation a = CreatePassage();
            Simulation b = CreatePassage();
            Simulation? loaded = null;

            for (int tick = 1; tick < Ticks; tick++)
            {
                a.Step(NoCommands);
                b.Step(NoCommands);
                loaded?.Step(NoCommands);
                Assert.Equal(a.World.ComputeHash(), b.World.ComputeHash());

                if (loaded == null && CountWithHome(a.World.Entities) > 0)
                {
                    loaded = new Simulation(RoundTrip(a.World));
                }

                if (loaded != null)
                {
                    Assert.Equal(a.World.ComputeHash(), loaded.World.ComputeHash());
                }
            }

            Assert.NotNull(loaded);
        }

        /// <summary>Skupina + plná chodba spojenců, rozkaz vydaný v kroku 0.</summary>
        private static Simulation CreatePassage()
        {
            var simulation = new Simulation(13, CorridorMap.Value, AlliedTeams);
            List<Entity> group = SpawnGroup(simulation.World);
            FillCorridor(simulation.World, Other, WallStart + 5, WallEnd - 5);
            simulation.Step(new[] { new MoveCommand(Mover, 0, Ids(group), Target) });
            return simulation;
        }

        /// <summary>Projde skupina za 600 kroků zátarasem 3 sloupců stojících jednotek hráče 1?</summary>
        private static bool GroupGetsThrough(int[] teams)
        {
            var simulation = new Simulation(14, CorridorMap.Value, teams);
            List<Entity> group = SpawnGroup(simulation.World);
            FillCorridor(simulation.World, Other, 60, 62);
            simulation.Step(new[] { new MoveCommand(Mover, 0, Ids(group), Target) });
            for (int tick = 1; tick < 600; tick++)
            {
                simulation.Step(NoCommands);
            }

            foreach (Entity unit in group)
            {
                if (unit.Position.X <= Fix.FromInt(WallEnd + 1))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>12 bojovníků hráče 0 v bloku 4 × 3 vlevo od stěny, naproti chodbě.</summary>
        private static List<Entity> SpawnGroup(World world)
        {
            var group = new List<Entity>(GroupSize);
            for (int i = 0; i < GroupSize; i++)
            {
                var tile = new TileCoord(20 + (i % 4), CorridorTop + (i / 4));
                group.Add(world.CreateUnit(Mover, Warrior, tile.Center));
            }

            return group;
        }

        /// <summary>Postaví stojící bojovníky na KAŽDOU dlaždici chodby ve sloupcích <paramref name="fromX"/> až <paramref name="toX"/>.</summary>
        private static List<Entity> FillCorridor(World world, int owner, int fromX, int toX)
        {
            var units = new List<Entity>();
            for (int x = fromX; x <= toX; x++)
            {
                for (int y = CorridorTop; y < CorridorTop + CorridorWidth; y++)
                {
                    // Nepřátelé jsou figuríny bez souboje (úkol 5.1): test ověřuje pravidla
                    // pohybu (tvrdé blokování), ne boj; spojenci jsou skuteční bojovníci.
                    var position = new TileCoord(x, y).Center;
                    units.Add(world.AreAllies(Mover, owner)
                        ? world.CreateUnit(owner, Warrior, position)
                        : world.CreatePassiveUnit(owner, Warrior, position));
                }
            }

            return units;
        }

        /// <summary>Jde ještě někdo, nebo se někdo vrací na stanoviště?</summary>
        private static bool AnyBusy(World world)
        {
            foreach (Entity entity in world.Entities)
            {
                if (entity.HasMoveTarget || entity.HasHome)
                {
                    return true;
                }
            }

            return false;
        }

        private static int CountWithHome(IEnumerable<Entity> units)
        {
            int count = 0;
            foreach (Entity unit in units)
            {
                if (unit.HasHome)
                {
                    count++;
                }
            }

            return count;
        }

        private static void AssertNobodyOnImpassableTile(World world)
        {
            foreach (Entity entity in world.Entities)
            {
                TileCoord tile = TileCoord.FromPosition(entity.Position);
                Assert.True(
                    world.Map.IsPassable(entity.MovementIndex, tile.X, tile.Y),
                    $"Krok {world.CurrentTick}: jednotka {entity.Id} je ve skále na {entity.Position}.");
            }
        }

        private static EntityId[] Ids(List<Entity> units)
        {
            var ids = new EntityId[units.Count];
            for (int i = 0; i < ids.Length; i++)
            {
                ids[i] = units[i].Id;
            }

            return ids;
        }

        private static World RoundTrip(World world)
        {
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                world.WriteSnapshot(writer);
            }

            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            return World.ReadSnapshot(reader, world.Map);
        }
    }
}
