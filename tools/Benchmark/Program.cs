using System;
using System.IO;
using System.Text;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Tools.Benchmark
{
    /// <summary>
    /// Vstupní bod měření výkonu: načte data a mapu <c>test_8p_512.map</c>
    /// a vypíše tabulky (Markdown) pro flow field, hash stavu, viditelnost,
    /// příchod skupiny, příjem z těžby a souboj.
    /// </summary>
    /// <remarks>
    /// Spuštění z kořene repozitáře:
    /// <code>dotnet run -c Release --project tools/Benchmark</code>
    /// Nepovinný argument <c>flow</c>, <c>hash</c>, <c>vision</c>, <c>arrival</c>, <c>gather</c> nebo <c>combat</c> spustí jen jednu část.
    /// <c>arrival &lt;mapa&gt;</c> navíc pustí dav přes další mapu pro 2 hráče (srovnání variant mapy).
    /// <c>density-seeds &lt;od&gt; &lt;do&gt;</c> změří scénu hustoty pro rozsah seedů rozkazů (jen na vyžádání, ne v „all“).
    /// </remarks>
    internal static class Program
    {
        /// <summary>Mapa, na které se měří (zadání úkolu 3.3).</summary>
        private const string MapFile = "test_8p_512.map";

        /// <summary>Spustí měření.</summary>
        private static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            string part = args.Length > 0 ? args[0] : "all";

            string dataDirectory = FindDataDirectory();
            GameData data = GameDataLoader.Load(dataDirectory);
            Map map = MapLoader.Load(Path.Combine(dataDirectory, "maps", MapFile), data);
            Console.WriteLine("Mapa: " + MapFile + " (" + map.Width + " × " + map.Height + ")");
            Console.WriteLine();

            if (part == "all" || part == "flow")
            {
                FlowFieldBenchmark.Run(map);
            }

            if (part == "all" || part == "hash")
            {
                HashBenchmark.Run(map);
            }

            if (part == "all" || part == "vision")
            {
                VisionBenchmark.Run(map);
            }

            if (part == "all" || part == "arrival")
            {
                string? extraCrowdMap = part == "arrival" && args.Length > 1 ? args[1] : null;
                ArrivalBenchmark.Run(data, Path.Combine(dataDirectory, "maps"), extraCrowdMap);
            }

            if (part == "density-seeds")
            {
                ulong fromSeed = args.Length > 1 ? ulong.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 1;
                ulong toSeed = args.Length > 2 ? ulong.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : fromSeed + 11;
                ArrivalBenchmark.DensitySeeds(data, fromSeed, toSeed);
            }

            if (part == "all" || part == "gather")
            {
                GatherBenchmark.Run(data);
            }

            if (part == "all" || part == "combat")
            {
                CombatBenchmark.Run(data, map);
            }

            return 0;
        }

        /// <summary>Najde složku <c>data/</c> vedle <c>project.godot</c> směrem nahoru od aktuální složky.</summary>
        private static string FindDataDirectory()
        {
            DirectoryInfo? directory = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "project.godot")))
                {
                    return Path.Combine(directory.FullName, "data");
                }

                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException("Nenalezen kořen repozitáře (project.godot). Spusť nástroj z repozitáře.");
        }
    }
}
