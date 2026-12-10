using System.Collections.Generic;
using System.Text.Json.Nodes;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Úkol 5.0: oba mechanismy (A – přednost ve skupině podle postupu na trase,
    /// B – míření po flow fieldu v ostrém ohybu) jdou vypnout v datech
    /// (<c>group_yield.detect_ticks</c> = 0, <c>steering.lookahead_tiles</c> = 0)
    /// a každý funguje i bez druhého.
    /// </summary>
    /// <remarks>
    /// Proč: kdyby oprava fungovala jen v kombinaci, nevěděli bychom, který
    /// mechanismus chybu skutečně řeší, a pozdější úprava jednoho by mohla
    /// tiše rozbít druhý. Vypnutí obou zároveň ověřuje, že scéna původní chybu
    /// opravdu vyvolá – jinak by test esíčka nic nedokazoval.
    /// </remarks>
    public class GroupYieldToggleTests
    {
        /// <summary>Kolik kroků stačí, aby uvízlý dav byl jistě uvízlý (původně ~145 jednotek i po 4 000 krocích).</summary>
        private const int StuckCheckTicks = SBendTests.MaxTicks;

        /// <summary>
        /// Bez A i B dav v esíčku uvízne (reprodukce původní chyby): po 4 000
        /// krocích má rozkaz ještě desítky jednotek.
        /// </summary>
        [Fact]
        public void BothOff_CrowdStuckInSBend()
        {
            CrowdRun run = RunSBend(detectTicks: 0, lookahead: "0");
            Assert.True(run.StillMoving().Count > 50, $"Bez A i B uvízlo jen {run.StillMoving().Count} jednotek – scéna chybu nereprodukuje.");
            Assert.Equal(0, run.GroupYieldActivations);
        }

        /// <summary>Jen A (B vypnuté): dav esíčkem projde a A se opravdu spouští.</summary>
        [Fact]
        public void OnlyA_CrowdPassesSBend()
        {
            CrowdRun run = RunSBend(detectTicks: 5, lookahead: "0");
            Assert.True(run.StillMoving().Count == 0, $"Jen s A uvízlo {run.StillMoving().Count} jednotek.");
            Assert.True(run.GroupYieldActivations > 0, "A se ani jednou nespustilo.");
        }

        /// <summary>
        /// Jen B (A vypnuté): dav esíčkem projde, A se nespustí ani jednou
        /// a žádná jednotka v žádném kroku nestojí na neprůchozí dlaždici –
        /// míření dopředu nezkracuje roh přes skálu.
        /// </summary>
        [Fact]
        public void OnlyB_CrowdPassesSBend_NoCornerCutting()
        {
            string? cut = null;
            CrowdRun run = RunSBend(detectTicks: 0, lookahead: "3/2", world =>
            {
                foreach (Entity unit in world.Entities)
                {
                    TileCoord tile = TileCoord.FromPosition(unit.Position);
                    if (cut == null && world.Map.GetSpeedPercent(unit.MovementIndex, tile.X, tile.Y) == 0)
                    {
                        cut = $"Krok {world.CurrentTick}: {unit.Id} stojí na neprůchozí dlaždici {tile}.";
                    }
                }
            });

            Assert.Null(cut);
            Assert.True(run.StillMoving().Count == 0, $"Jen s B uvízlo {run.StillMoving().Count} jednotek.");
            Assert.Equal(0, run.GroupYieldActivations);
        }

        /// <summary>
        /// Na volné ploše bez překážek B trasu nemění: skupina i jednotlivec
        /// mají se zapnutým i vypnutým mířením v každém kroku stejný hash.
        ///
        /// Proč je to důležité: B má pomáhat jen v ostrém ohybu zablokovaným
        /// jednotkám. Kdyby měnil i obyčejnou chůzi, změnil by chování všech
        /// ostatních pravidel pohybu (příchod, uhýbání) – a jejich testy.
        /// </summary>
        [Fact]
        public void OnOpenPlane_LookaheadDoesNotChangeMovement()
        {
            Assert.Equal(RunOpenPlane("0"), RunOpenPlane("3/2"));
        }

        private static CrowdRun RunSBend(int detectTicks, string lookahead, System.Action<World>? afterStep = null)
        {
            using var fixture = new DataFixture();
            fixture.Edit("movement.json", root => SetToggles(root, detectTicks, lookahead));
            GameData data = fixture.Load();
            var run = new CrowdRun(SBendTests.LoadSBendMap(data), 42) { AfterStep = afterStep };
            List<Entity> crowd = run.Spawn(0, data.GetUnit("elves_warrior"), SBendTests.Spawn, SBendTests.CrowdSize);
            run.Order(0, crowd, SBendTests.Target);
            run.RunUntilIdle(StuckCheckTicks);
            return run;
        }

        private static IReadOnlyList<ulong> RunOpenPlane(string lookahead)
        {
            using var fixture = new DataFixture();
            fixture.Edit("movement.json", root => SetToggles(root, detectTicks: 0, lookahead));
            GameData data = fixture.Load();
            Map map = MapLoader.Parse(new MapTextBuilder(128, 128).Build(), "plocha.map", data);
            var run = new CrowdRun(map, 3, recordHashes: true);
            UnitDef warrior = data.GetUnit("elves_warrior");
            List<Entity> group = run.Spawn(0, warrior, new TileCoord(20, 20), 12);
            List<Entity> single = run.Spawn(0, warrior, new TileCoord(20, 100), 1);
            run.Order(0, group, new TileCoord(100, 70).Center);
            run.Order(0, single, new TileCoord(90, 30).Center);
            run.RunUntilIdle(1500);
            return run.Hashes;
        }

        private static void SetToggles(JsonObject root, int detectTicks, string lookahead)
        {
            root["group_yield"]!["detect_ticks"] = detectTicks;
            root["steering"]!["lookahead_tiles"] = lookahead == "0" ? JsonValue.Create(0) : JsonValue.Create(lookahead);
        }
    }
}
