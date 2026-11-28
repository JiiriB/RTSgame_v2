using System;
using System.Collections.Generic;
using System.IO;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Seznam povrchů terénu z <c>data/surfaces.json</c> – data JEN pro prezentaci.
    /// </summary>
    /// <remarks>
    /// Záměrně NENÍ součástí <see cref="GameData"/>: herní data musí mít všichni
    /// hráči stejná (jinak desync), povrchy ne – hráč si klidně může nainstalovat
    /// jiné textury. Oddělené načítání tuto hranici drží i v kódu: simulace
    /// k povrchům nemá přístup, protože je nikdy nedostane.
    /// </remarks>
    public sealed class SurfaceCatalog
    {
        /// <summary>Soubor se seznamem povrchů (relativně ke složce <c>data/</c>).</summary>
        public const string SurfacesFile = "surfaces.json";

        /// <summary>
        /// Nejvýš 256 povrchů: grafická vrstva ukládá index povrchu do jednoho bajtu.
        /// </summary>
        public const int MaxSurfaces = byte.MaxValue + 1;

        /// <summary>Velikost tabulky znak → povrch (všechny znaky ASCII).</summary>
        private const int AsciiTableSize = 128;

        /// <summary>Znak (ASCII) → index povrchu, nebo −1.</summary>
        private readonly int[] bySymbol;

        private SurfaceCatalog(IReadOnlyList<SurfaceDef> surfaces)
        {
            Surfaces = surfaces;
            bySymbol = new int[AsciiTableSize];
            Array.Fill(bySymbol, -1);
            for (int i = 0; i < surfaces.Count; i++)
            {
                char symbol = surfaces[i].Symbol;
                if (symbol > '\0' && symbol < AsciiTableSize)
                {
                    bySymbol[symbol] = i;
                }
            }
        }

        /// <summary>Povrchy v pořadí ze souboru. Index = hodnota v grafické vrstvě mapy.</summary>
        public IReadOnlyList<SurfaceDef> Surfaces { get; }

        /// <summary>Najde povrch podle znaku v textové mapě.</summary>
        /// <returns>True a index povrchu, pokud znak nějakému povrchu patří.</returns>
        public bool TryGetBySymbol(char symbol, out int surfaceIndex)
        {
            surfaceIndex = symbol < AsciiTableSize ? bySymbol[symbol] : -1;
            return surfaceIndex >= 0;
        }

        /// <summary>Index povrchu podle id, nebo −1.</summary>
        public int IndexOf(string id)
        {
            for (int i = 0; i < Surfaces.Count; i++)
            {
                if (string.Equals(Surfaces[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Načte a zvaliduje <c>surfaces.json</c> ze složky dat.
        /// </summary>
        /// <exception cref="DirectoryNotFoundException">Když složka neexistuje.</exception>
        /// <exception cref="GameDataException">Když soubor chybí nebo obsahuje chyby.</exception>
        public static SurfaceCatalog Load(string dataDirectory)
        {
            if (!Directory.Exists(dataDirectory))
            {
                throw new DirectoryNotFoundException("Složka s daty neexistuje: " + dataDirectory);
            }

            var errors = new DataErrorList();
            SurfaceCatalog? catalog = GameDataLoader.ReadFile(dataDirectory, SurfacesFile, errors, Parse);
            errors.ThrowIfAny();
            return catalog!;
        }

        /// <summary>Přečte kořenový objekt <c>{ "surfaces": [ … ] }</c>.</summary>
        private static SurfaceCatalog Parse(JsonObjectReader reader)
        {
            var surfaces = new List<SurfaceDef>();
            foreach (JsonObjectReader item in reader.ReadObjectList("surfaces"))
            {
                SurfaceDef surface = SurfaceDef.Parse(item);
                foreach (SurfaceDef other in surfaces)
                {
                    if (string.Equals(other.Id, surface.Id, StringComparison.Ordinal))
                    {
                        reader.AddError("surfaces", "povrch \"" + surface.Id + "\" je uveden dvakrát.");
                    }
                    else if (surface.Symbol != '\0' && other.Symbol == surface.Symbol)
                    {
                        reader.AddError("surfaces", "znak \"" + surface.Symbol + "\" používá povrch \"" + other.Id + "\" i \"" + surface.Id + "\".");
                    }
                }

                surfaces.Add(surface);
            }

            if (surfaces.Count == 0 && reader.Has("surfaces"))
            {
                reader.AddError("surfaces", "seznam povrchů nesmí být prázdný.");
            }
            else if (surfaces.Count > MaxSurfaces)
            {
                reader.AddError("surfaces", "nejvýš " + MaxSurfaces + " povrchů.");
            }

            reader.EnsureNoUnknownKeys();
            return new SurfaceCatalog(surfaces);
        }
    }
}
