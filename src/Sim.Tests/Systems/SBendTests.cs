using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;
using Rts.Sim.Systems.Pathfinding;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Úkol 5.0: uváznutí davu v lomeném průchodu („esíčku“) na výřezu PŮVODNÍ
    /// mapy Brody (před úpravou v úkolu 4.1) – přednost podle postupu na trase
    /// (A) a míření podle flow fieldu (B).
    /// </summary>
    /// <remarks>
    /// Mapa <c>src/Sim.Tests/Maps/s_bend_brody.map</c> je výřez dlaždice po dlaždici,
    /// takže geometrie přesně odpovídá chybě: dav 200 bojovníků v ohybu dřív
    /// uvízl (145 jednotek nedošlo ani za 4 000 kroků, nejdelší zablokování
    /// 3 786 kroků v kuse).
    /// </remarks>
    public class SBendTests
    {
        /// <summary>Velikost davu z původní chyby.</summary>
        public const int CrowdSize = 200;

        /// <summary>Nejvýš kroků na průchod davu (dřív se dav neustálil nikdy; teď ~1 800–2 100).</summary>
        public const int MaxTicks = 4000;

        /// <summary>
        /// Jak daleko od cíle smí skončit jednotka davu (dlaždice). Naměřeno
        /// 12/2026 nejvýš 14,5 – start je od cíle ~70 dlaždic za ohybem, takže
        /// tolerance bezpečně odliší „došel“ od „uvízl v ohybu“.
        /// </summary>
        public const int ArrivalRadiusTiles = 18;

        /// <summary>Start davu na západním břehu pod ohybem (dlaždice výřezu).</summary>
        public static readonly TileCoord Spawn = new TileCoord(30, 90);

        /// <summary>Cíl na východním břehu za ohybem.</summary>
        public static readonly FixVec2 Target = new TileCoord(95, 60).Center;

        private static UnitDef Warrior => TestMaps.Data.GetUnit("elves_warrior");

        /// <summary>Cesta k výřezu původní mapy Brody.</summary>
        public static string SBendMapPath => Path.Combine(RepoPaths.RepositoryRoot, "src", "Sim.Tests", "Maps", "s_bend_brody.map");

        /// <summary>
        /// PŮVODNÍ CHYBA: dav 200 bojovníků projde esíčkem a všichni skončí
        /// u cíle; nikdo nečeká věčně. Druhý běh se stejným vstupem má v každém
        /// kroku stejný hash.
        ///
        /// Proč je to důležité: zaseknutá armáda v úzkém místě by rozbila souboj,
        /// útok za pohybu i AI (všechny stojí na pohybu).
        /// </summary>
        [Fact]
        public void Crowd200_PassesSBend_NobodyStuck_Deterministic()
        {
            CrowdRun first = RunCrowd(recordHashes: true);
            CrowdRun second = RunCrowd(recordHashes: true);

            Assert.True(first.StillMoving().Count == 0, $"Po {MaxTicks} krocích má rozkaz ještě {first.StillMoving().Count} jednotek.");
            Fix farthest = CrowdRun.FarthestFrom(first.World.Entities, Target);
            Assert.True(farthest <= Fix.FromInt(ArrivalRadiusTiles), $"Jednotka skončila {farthest} dlaždice od cíle (povoleno {ArrivalRadiusTiles}).");
            Assert.True(first.GroupYieldActivations > 0, "Přednost ve skupině se ani jednou nespustila – test nic neověřuje.");
            Assert.Equal(first.Hashes, second.Hashes);
        }

        /// <summary>
        /// Přednost v průběhu skutečného průchodu davu: v KAŽDÉM kroku platí pro
        /// každou jednotku, která uhýbá spoluhráči (úkol 5.0 A):
        /// 1) spoluhráč, kterému uhýbá, je blíž k cíli – jednotka blíž k cíli
        ///    neuhýbá jednotce za sebou (přesné pořadí se rozhoduje uprostřed
        ///    kroku, test proto toleruje jednu dlaždici, viz komentář níže),
        /// 2) je to jdoucí jednotka téhož rozkazu bez stanoviště (uhnutí podle A
        ///    stanoviště nezakládá – vracejí se jen stojící jednotky, 4.8).
        /// </summary>
        [Fact]
        public void YieldingUnit_AlwaysYieldsToUnitCloserToGoal_AndHasNoHome()
        {
            int checkedYields = 0;

            // Cena cesty každé jednotky na KONCI předchozího kroku. Uhnutí se
            // rozhoduje v YieldPass, tedy až po hlavním pohybu kroku – mezitím
            // mohla každá z obou jednotek překročit nejvýš jednu hranu dlaždice
            // (rychlost < 1 dlaždice za krok, cena se mění po celých dlaždicích).
            // Proto tolerance jedné úhlopříčné hrany; „vůdce“ za uhýbajícím o víc
            // než dlaždici by byl skutečná chyba priority.
            long tolerance = PathCostTable.EdgeCost(PathCostTable.FullSpeedTileCost, PathCostTable.FullSpeedTileCost, diagonal: true);
            var previousCost = new Dictionary<int, long>();
            var run = new CrowdRun(LoadSBendMap(), 42);
            run.AfterStep = world =>
            {
                foreach (Entity unit in world.Entities)
                {
                    if (unit.YieldingToUnit == 0 || !previousCost.ContainsKey(unit.Id.Value))
                    {
                        continue;
                    }

                    checkedYields++;
                    Entity leader = world.GetEntity(new EntityId(unit.YieldingToUnit));
                    Assert.True(unit.HasMoveTarget && !unit.HasHome, $"Krok {world.CurrentTick}: uhýbající {unit.Id} nejde nebo má stanoviště.");
                    Assert.Equal(unit.MoveOrderId, leader.MoveOrderId);
                    long unitCost = previousCost[unit.Id.Value];
                    long leaderCost = previousCost[leader.Id.Value];
                    Assert.True(leaderCost <= unitCost + tolerance, $"Krok {world.CurrentTick}: {unit.Id} (cena {unitCost}) uhýbá {leader.Id} (cena {leaderCost}), který byl o víc než dlaždici dál od cíle.");
                }

                previousCost.Clear();
                foreach (Entity unit in world.Entities)
                {
                    previousCost[unit.Id.Value] = MovementSystem.PathProgressCost(world, unit);
                }
            };

            List<Entity> crowd = run.Spawn(0, Warrior, Spawn, CrowdSize);
            run.Order(0, crowd, Target);
            Assert.True(run.RunUntilIdle(MaxTicks), "Dav se nezastavil.");
            Assert.True(checkedYields > 0, "Nikdo neuhýbal – test nic neověřuje.");
        }

        /// <summary>
        /// Funkce priority je ÚPLNÉ a ANTISYMETRICKÉ uspořádání na všech dvojicích
        /// davu uprostřed průchodu: pro dvě různé jednotky má přednost vždy právě
        /// jedna, sign(Compare(a, b)) = −sign(Compare(b, a)), po seřazení má každá
        /// dřívější přednost před každou pozdější (tranzitivita) a při shodné ceně
        /// cesty rozhodne nižší EntityId.
        ///
        /// Proč je to důležité: deadlock v esíčku vznikl právě tím, že vztah
        /// „kdo komu uhne“ nebyl antisymetrický. Kdyby funkce priority pro
        /// nějakou dvojici dala „obě mají přednost“ nebo cyklus A &lt; B &lt; C &lt; A,
        /// skupina by se mohla zaseknout znovu.
        /// </summary>
        [Fact]
        public void Priority_IsTotalAndAntisymmetric_OnAllPairsOfCrowd()
        {
            const int MidRunTicks = 250;
            var run = new CrowdRun(LoadSBendMap(), 7);
            List<Entity> crowd = run.Spawn(0, Warrior, Spawn, 120);
            run.Order(0, crowd, Target);
            run.RunUntilIdle(MidRunTicks);
            World world = run.World;

            List<Entity> moving = run.StillMoving();
            Assert.True(moving.Count > 50, "Uprostřed průchodu má jít většina davu.");

            int sameCostPairs = 0;
            for (int i = 0; i < moving.Count; i++)
            {
                for (int j = i + 1; j < moving.Count; j++)
                {
                    Entity a = moving[i];
                    Entity b = moving[j];
                    int ab = MovementSystem.CompareProgress(world, a, b);
                    int ba = MovementSystem.CompareProgress(world, b, a);
                    Assert.True(ab != 0, $"Jednotky {a.Id} a {b.Id} jsou si „rovné“ – nikdo nemá přednost.");
                    Assert.Equal(Math.Sign(ab), -Math.Sign(ba));

                    if (MovementSystem.PathProgressCost(world, a) == MovementSystem.PathProgressCost(world, b))
                    {
                        sameCostPairs++;
                        Assert.Equal(Math.Sign(a.Id.Value.CompareTo(b.Id.Value)), Math.Sign(ab));
                    }
                }
            }

            Assert.True(sameCostPairs > 0, "Žádná dvojice se shodnou cenou – pravidlo EntityId se netestuje.");

            // Tranzitivita: cyklus by po seřazení nedal konzistentní pořadí.
            moving.Sort((a, b) => MovementSystem.CompareProgress(world, a, b));
            for (int i = 0; i < moving.Count; i++)
            {
                for (int j = i + 1; j < moving.Count; j++)
                {
                    Assert.True(MovementSystem.CompareProgress(world, moving[i], moving[j]) < 0, $"Uspořádání není tranzitivní ({moving[i].Id}, {moving[j].Id}).");
                }
            }
        }

        /// <summary>
        /// Uložení a načtení hry UPROSTŘED uhýbání (někdo právě uhýbá spoluhráči):
        /// hash po načtení = hash před uložením a obě simulace pak mají v každém
        /// z dalších kroků stejný hash.
        ///
        /// Proč je to důležité: stav uhýbání (komu a od kdy) musí být ve stavu
        /// i ve snapshotu (CLAUDE.md, sekce 2). Kdyby chyběl, načtená hra by
        /// uhýbání zapomněla a rozešla se s ostatními hráči.
        /// </summary>
        [Fact]
        public void SaveLoad_DuringGroupYield_SameHashEveryTick()
        {
            const int CompareTicks = 300;
            Map map = LoadSBendMap();
            var run = new CrowdRun(map, 42);
            List<Entity> crowd = run.Spawn(0, Warrior, Spawn, CrowdSize);
            run.Order(0, crowd, Target);

            // Najít krok, kdy někdo uhýbá už aspoň krok („od kdy“ < teď).
            bool found = false;
            for (int i = 0; i < MaxTicks && !found; i++)
            {
                run.RunUntilIdle(1);
                foreach (Entity unit in run.World.Entities)
                {
                    found |= unit.YieldingToUnit != 0 && unit.YieldingSince < run.World.CurrentTick;
                }
            }

            Assert.True(found, "Nikdo neuhýbal – nic se netestuje.");
            World loadedWorld = RoundTrip(run.World, map);
            Assert.Equal(run.World.ComputeHash(), loadedWorld.ComputeHash());

            var loaded = new Simulation(loadedWorld);
            for (int i = 0; i < CompareTicks; i++)
            {
                run.Simulation.Step(Array.Empty<Command>());
                loaded.Step(Array.Empty<Command>());
                Assert.True(run.World.ComputeHash() == loaded.World.ComputeHash(), $"Rozchod po načtení v kroku {run.World.CurrentTick}.");
            }
        }

        /// <summary>Načte výřez původní mapy Brody s daty <paramref name="data"/> (null = skutečná data).</summary>
        internal static Map LoadSBendMap(GameData? data = null) => MapLoader.Load(SBendMapPath, data ?? TestMaps.Data);

        private static CrowdRun RunCrowd(bool recordHashes)
        {
            var run = new CrowdRun(LoadSBendMap(), 42, recordHashes);
            List<Entity> crowd = run.Spawn(0, Warrior, Spawn, CrowdSize);
            run.Order(0, crowd, Target);
            run.RunUntilIdle(MaxTicks);
            return run;
        }

        private static World RoundTrip(World world, Map map)
        {
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                world.WriteSnapshot(writer);
            }

            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            return World.ReadSnapshot(reader, map);
        }
    }
}
