using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Úkol 5.0: skupiny různé velikosti projdou pravoúhlým ohybem chodby šířky
    /// 2 a 3 – ohyb ze skály, z lesa (stromy) i z budovy.
    /// </summary>
    /// <remarks>
    /// Les a budovu pravidlo C (šířka průchodů na mapě) nevidí: stromy zmizí,
    /// budovy vzniknou až za hry. Úzký ohyb z nich tedy může vzniknout na
    /// jakékoli mapě a pohyb ho musí zvládnout sám.
    /// </remarks>
    public class BendTests
    {
        /// <summary>Nejvýš kroků na průchod (trasa ~140 dlaždic ≈ 470 kroků chůze; rezerva na frontu ve dvou ohybech).</summary>
        private const int MaxTicks = 3000;

        /// <summary>
        /// Jak daleko od cíle smí skončit jednotka (dlaždice). Shluk 20 bojovníků
        /// má poloměr ~3 dlaždice; místnost B končí 11 dlaždic od cíle, takže
        /// „nedošel“ = zůstal v chodbě a tolerance to bezpečně pozná.
        /// </summary>
        private const int ArrivalRadiusTiles = 8;

        /// <summary>Tvrdý strop čekání 4.9a: 2 minuty = 1 200 kroků (CLAUDE.md).</summary>
        private const int HardWaitCapTicks = 1200;

        private static UnitDef Warrior => TestMaps.Data.GetUnit("elves_warrior");

        /// <summary>
        /// Skupina projde oběma ohyby, všichni skončí u cíle a žádná jednotka
        /// nestojí zablokovaná déle než tvrdý strop čekání 4.9a (2 minuty).
        ///
        /// Proč je to důležité: původní chyba (dvě jednotky téhož rozkazu míří
        /// na střed stejné dlaždice ohybu a nikdo neustoupí) nezávisela na
        /// velikosti skupiny ani na tom, z čeho je ohyb – proto všechny kombinace.
        /// </summary>
        [Theory]
        [InlineData(2, BendMaps.BendKind.Rock, 2)]
        [InlineData(2, BendMaps.BendKind.Rock, 5)]
        [InlineData(2, BendMaps.BendKind.Rock, 20)]
        [InlineData(3, BendMaps.BendKind.Rock, 2)]
        [InlineData(3, BendMaps.BendKind.Rock, 5)]
        [InlineData(3, BendMaps.BendKind.Rock, 20)]
        [InlineData(2, BendMaps.BendKind.Trees, 2)]
        [InlineData(2, BendMaps.BendKind.Trees, 5)]
        [InlineData(2, BendMaps.BendKind.Trees, 20)]
        [InlineData(3, BendMaps.BendKind.Trees, 5)]
        [InlineData(3, BendMaps.BendKind.Trees, 20)]
        [InlineData(2, BendMaps.BendKind.Building, 2)]
        [InlineData(2, BendMaps.BendKind.Building, 5)]
        [InlineData(2, BendMaps.BendKind.Building, 20)]
        [InlineData(3, BendMaps.BendKind.Building, 5)]
        [InlineData(3, BendMaps.BendKind.Building, 20)]
        public void Group_PassesBend(int width, BendMaps.BendKind kind, int groupSize)
        {
            var run = new CrowdRun(BendMaps.Build(width, kind), 11);
            if (kind == BendMaps.BendKind.Building)
            {
                BendMaps.AddBuilding(run.World, 0);
            }

            List<Entity> group = run.Spawn(0, Warrior, BendMaps.Start, groupSize);
            run.Order(0, group, BendMaps.Target);

            Assert.True(run.RunUntilIdle(MaxTicks), $"Po {MaxTicks} krocích má rozkaz ještě {run.StillMoving().Count} z {groupSize} jednotek.");
            Fix farthest = CrowdRun.FarthestFrom(group, BendMaps.Target);
            Assert.True(farthest <= Fix.FromInt(ArrivalRadiusTiles), $"Jednotka skončila {farthest} dlaždice od cíle.");
            Assert.True(
                run.LongestBlockedStreak < HardWaitCapTicks,
                $"Jednotka stála zablokovaná {run.LongestBlockedStreak} kroků v kuse.");
        }
    }
}
