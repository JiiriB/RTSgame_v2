using System;
using System.IO;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Tools.MapGenerator
{
    /// <summary>
    /// Vstupní bod generátoru testovacích map. Zapíše mapy do <c>data/maps/</c>
    /// a každou hned načte zpět stejným kódem jako hra – rozbitá mapa se tak
    /// nikdy nedostane do repozitáře bez povšimnutí.
    /// </summary>
    internal static class Program
    {
        /// <summary>Soubor, podle kterého se pozná kořen repozitáře.</summary>
        private const string RootMarkerFile = "project.godot";

        private static int Main()
        {
            string root = FindRoot();
            string dataDirectory = Path.Combine(root, "data");
            string mapsDirectory = Path.Combine(dataDirectory, "maps");
            GameData data = GameDataLoader.Load(dataDirectory);
            SurfaceCatalog surfaces = SurfaceCatalog.Load(dataDirectory);

            Generate(
                TwoPlayerMap.Build(),
                Path.Combine(mapsDirectory, "test_2p_256" + MapLoader.MapExtension),
                "Brody (test, 2 hráči)",
                data,
                surfaces);

            Generate(
                EightPlayerMap.Build(),
                Path.Combine(mapsDirectory, "test_8p_512" + MapLoader.MapExtension),
                "Kruh (test, 8 hráčů)",
                data,
                surfaces);

            return 0;
        }

        private static void Generate(MapCanvas canvas, string path, string name, GameData data, SurfaceCatalog surfaces)
        {
            canvas.Write(path, name, new[]
            {
                "Testovací mapa – VYGENEROVÁNO nástrojem tools/MapGenerator, neupravuj ručně.",
                "Formát popisuje data/maps/README.md.",
            });

            // Kontrola: načíst zpět herní i grafickou vrstvu.
            Map map = MapLoader.Load(path, data);
            MapSurfaceLoader.Load(path, surfaces);

            Console.WriteLine(Path.GetFileName(path) + ": " + map.Width + "×" + map.Height + ", hráčů " + map.PlayerCount
                + ", ložisek " + map.Deposits.Count);
            for (int m = 0; m < data.Movement.MovementTypes.Count; m++)
            {
                if (map.Regions.HasRegions(m))
                {
                    Console.WriteLine("  oblasti " + data.Movement.MovementTypes[m].Id + ": " + map.Regions.GetRegionCount(m));
                }
            }
        }

        private static string FindRoot()
        {
            DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, RootMarkerFile)))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            throw new InvalidOperationException("Kořen repozitáře (" + RootMarkerFile + ") nenalezen.");
        }
    }
}
