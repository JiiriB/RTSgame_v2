using System;
using System.Collections.Generic;
using System.IO;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Načte GRAFICKOU vrstvu mapy – sekci <c>[visual.surface]</c> – pro
    /// prezentaci. Protějšek <see cref="MapLoader"/>, který tutéž sekci přeskakuje.
    /// </summary>
    /// <remarks>
    /// Z hlavičky <c>[map]</c> čte jen šířku a výšku; ostatní sekce ignoruje.
    /// Rozměry se tu znovu nevalidují proti rozsahu 128–1024 – to je pravidlo
    /// herní vrstvy, kterou prezentace vždy načte také.
    /// </remarks>
    public static class MapSurfaceLoader
    {
        /// <summary>Sekce s mřížkou povrchů.</summary>
        public const string SurfaceSection = MapTextReader.VisualSectionPrefix + "surface";

        /// <summary>
        /// Načte grafickou vrstvu ze souboru mapy.
        /// </summary>
        /// <exception cref="FileNotFoundException">Když soubor neexistuje.</exception>
        /// <exception cref="GameDataException">Když vrstva chybí nebo obsahuje chyby.</exception>
        public static MapSurfaceLayer Load(string path, SurfaceCatalog catalog)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Soubor mapy neexistuje: " + path, path);
            }

            return Parse(File.ReadAllText(path), Path.GetFileName(path), catalog);
        }

        /// <summary>
        /// Načte grafickou vrstvu z textu mapy.
        /// </summary>
        /// <exception cref="GameDataException">Když vrstva chybí nebo obsahuje chyby.</exception>
        public static MapSurfaceLayer Parse(string text, string source, SurfaceCatalog catalog)
        {
            var errors = new DataErrorList();
            List<MapTextSection> sections = MapTextReader.Split(
                text,
                source,
                errors,
                name => name == MapLoader.HeaderSection || name == SurfaceSection);

            MapTextSection? header = null;
            MapTextSection? surface = null;
            foreach (MapTextSection section in sections)
            {
                if (section.Name == MapLoader.HeaderSection)
                {
                    header = section;
                }
                else
                {
                    surface = section;
                }
            }

            if (header == null || surface == null)
            {
                errors.Add(source, "chybí sekce [" + (header == null ? MapLoader.HeaderSection : SurfaceSection) + "].");
                errors.ThrowIfAny();
            }

            Dictionary<string, KeyValuePair<int, string>> values = MapTextReader.ReadKeyValues(header!, source, errors);
            bool hasWidth = MapTextReader.TryReadInt(values, "width", header!, source, errors, out int width);
            bool hasHeight = MapTextReader.TryReadInt(values, "height", header!, source, errors, out int height);
            if (!hasWidth || !hasHeight || width < 1 || height < 1)
            {
                errors.Add(MapTextReader.Location(source, header!.HeaderLine), "[map]: neplatné rozměry.");
                errors.ThrowIfAny();
            }

            byte[] data = ReadSurfaces(surface!, width, height, catalog, source, errors);
            errors.ThrowIfAny();
            return new MapSurfaceLayer(width, height, data, catalog);
        }

        /// <summary>Převede mřížku znaků na indexy povrchů.</summary>
        /// <remarks>VÝKON: závisí na velikosti mapy – jeden průchod všemi dlaždicemi.</remarks>
        private static byte[] ReadSurfaces(MapTextSection section, int width, int height, SurfaceCatalog catalog, string source, DataErrorList errors)
        {
            var data = new byte[width * height];
            List<KeyValuePair<int, string>>? rows = MapTextReader.ReadGrid(section, width, height, source, errors);
            if (rows == null)
            {
                return data;
            }

            int reported = 0;
            for (int y = 0; y < height; y++)
            {
                string row = rows[y].Value;
                for (int x = 0; x < width; x++)
                {
                    if (catalog.TryGetBySymbol(row[x], out int index))
                    {
                        data[y * width + x] = (byte)index;
                    }
                    else if (reported < MapTextReader.MaxGridErrors)
                    {
                        errors.Add(
                            MapTextReader.Location(source, rows[y].Key),
                            "[" + SurfaceSection + "]: neznámý znak povrchu \"" + row[x] + "\" na dlaždici [" + x + ", " + y + "] (znaky jsou v " + SurfaceCatalog.SurfacesFile + ").");
                        reported++;
                    }
                }
            }

            return data;
        }
    }
}
