using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Rts.Sim;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Tools.Benchmark
{
    /// <summary>
    /// Měření příjmu (úkol 4.2): jeden elfí stavitel u velkého zlatého dolu
    /// ve vzdálenosti 3, 6, 12 a 20 dlaždic od hlavní budovy. Výsledek se
    /// porovná s modelem cyklu těžby (CLAUDE.md, „Model příjmu stavitele“).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Model jednoho cyklu (kroky simulace, 10 za sekundu):
    /// </para>
    /// <code>
    ///   těžba   G = ⌈ carry_capacity / (gather_rate × gather_multiplier) ⌉   (fixed-point jako simulace)
    ///   chůze   W = 2 × (d − 1) / move_speed                                 (d = mezera budova–důl v dlaždicích)
    ///   cyklus  C = G + W
    ///   příjem  = carry_capacity × 600 / C   za minutu
    /// </code>
    /// <para>
    /// Proč d − 1: stavitel těží z dlaždice těsně u dolu a odevzdá, jakmile
    /// vstoupí na dlaždici sousedící s budovou – mezi středy těchto dvou
    /// dlaždic je d − 1 dlaždic. Model zanedbává zlomky dlaždice při vstupu
    /// (odevzdání nastane už na hraně dlaždice, ne v jejím středu).
    /// </para>
    /// <para>
    /// Nástroj smí počítat v <c>double</c> – je mimo simulaci a jen vypisuje.
    /// </para>
    /// </remarks>
    internal static class GatherBenchmark
    {
        /// <summary>Měřené vzdálenosti dolu od budovy (zadání úkolu 4.2).</summary>
        private static readonly int[] Distances = { 3, 6, 12, 20 };

        /// <summary>Kolik odevzdání se měří (po prvním, které obsahuje cestu ze startu).</summary>
        private const int MeasuredDeliveries = 20;

        /// <summary>Strana testovací mapy (otevřená souš).</summary>
        private const int MapSize = 128;

        /// <summary>Levý horní roh hlavní budovy.</summary>
        private static readonly TileCoord MainOrigin = new TileCoord(20, 60);

        /// <summary>Kroků simulace za minutu.</summary>
        private const int TicksPerMinute = Simulation.TicksPerSecond * 60;

        /// <summary>Spustí měření a vypíše tabulku.</summary>
        public static void Run(GameData data)
        {
            UnitDef builder = data.GetUnit("elves_builder");
            BuildingDef main = data.GetBuilding("elves_main_building");
            DepositTypeDef mine = data.GetDepositType("gold_mine_large");

            Fix perTick = builder.GatherRate * mine.GatherMultiplier;
            long gatherTicks = ((builder.CarryCapacity * Fix.One.Raw) + perTick.Raw - 1) / perTick.Raw;
            double speed = (double)builder.MoveSpeed.Raw / Fix.Scale;

            Console.WriteLine("## Příjem elfího stavitele u velkého zlatého dolu");
            Console.WriteLine();
            Console.WriteLine("Nosnost " + builder.CarryCapacity + ", těžba " + Format(perTick.Raw / (double)Fix.Scale, 4)
                + " za krok (G = " + gatherTicks + " kroků), rychlost " + Format(speed, 2) + " dlaždice za krok.");
            Console.WriteLine();
            Console.WriteLine("| vzdálenost | cyklus – model | cyklus – měření | příjem/min – model | příjem/min – měření | rozdíl |");
            Console.WriteLine("|---:|---:|---:|---:|---:|---:|");

            foreach (int distance in Distances)
            {
                double modelCycle = gatherTicks + (2.0 * (distance - 1) / speed);
                double measuredCycle = MeasureCycle(data, builder, main, mine, distance);
                double modelIncome = builder.CarryCapacity * TicksPerMinute / modelCycle;
                double measuredIncome = builder.CarryCapacity * TicksPerMinute / measuredCycle;
                double difference = (measuredIncome - modelIncome) / modelIncome * 100;

                Console.WriteLine("| " + distance + " | " + Format(modelCycle, 1) + " | " + Format(measuredCycle, 1)
                    + " | " + Format(modelIncome, 1) + " | " + Format(measuredIncome, 1) + " | " + Format(difference, 1) + " % |");
            }

            Console.WriteLine();
        }

        /// <summary>
        /// Průměrná délka cyklu v krocích: doba mezi prvním a (1 + <see cref="MeasuredDeliveries"/>)-tým
        /// odevzdáním, dělená počtem odevzdání.
        /// </summary>
        private static double MeasureCycle(GameData data, UnitDef builderDef, BuildingDef main, DepositTypeDef mine, int distance)
        {
            // Důl na stejných řádcích jako střed budovy, mezera „distance“ dlaždic.
            int mineX = MainOrigin.X + main.Width + distance;
            int mineY = MainOrigin.Y + ((main.Height - mine.Height) / 2);
            Map map = MapLoader.Parse(MapText(mine.Id, mineX, mineY), "gather-benchmark.map", data);

            var players = new[] { new PlayerSetup(0, "elves") };
            var simulation = new Simulation(1, map, data, new MatchSettings(players, "normal", "normal"));
            World world = simulation.World;
            world.CreateBuilding(0, main, MainOrigin);
            Entity builder = world.CreateUnit(0, builderDef, new TileCoord(mineX - 1, mineY + 1).Center);

            simulation.Step(new List<Command> { new GatherCommand(0, 0, builder.Id, world.Deposits[0].Id) });
            int previous = world.GetResources(0).Get(mine.Yields);
            int firstDelivery = -1;
            int deliveries = 0;
            const int MaxTicks = 100_000;
            for (int tick = 0; tick < MaxTicks; tick++)
            {
                simulation.Step(Array.Empty<Command>());
                int stock = world.GetResources(0).Get(mine.Yields);
                if (stock == previous)
                {
                    continue;
                }

                previous = stock;
                if (firstDelivery < 0)
                {
                    firstDelivery = world.CurrentTick;
                    continue;
                }

                deliveries++;
                if (deliveries == MeasuredDeliveries)
                {
                    return (world.CurrentTick - firstDelivery) / (double)MeasuredDeliveries;
                }
            }

            throw new InvalidOperationException("Stavitel ve vzdálenosti " + distance + " nedokončil měření.");
        }

        /// <summary>Text mapy: otevřená souš, jeden start a jeden důl.</summary>
        private static string MapText(string mineType, int x, int y)
        {
            var text = new StringBuilder();
            text.Append("[map]\nname = Měření těžby\nwidth = ").Append(MapSize).Append("\nheight = ").Append(MapSize).Append("\nplayers = 1\n\n");
            text.Append("[starts]\n0 1 1\n\n");
            text.Append("[deposits]\n").Append(mineType).Append(' ').Append(x).Append(' ').Append(y).Append("\n\n");
            text.Append("[terrain]\n");
            string row = new string('.', MapSize);
            for (int i = 0; i < MapSize; i++)
            {
                text.Append(row).Append('\n');
            }

            return text.ToString();
        }

        private static string Format(double value, int decimals) => value.ToString("F" + decimals, CultureInfo.GetCultureInfo("cs-CZ"));
    }
}
