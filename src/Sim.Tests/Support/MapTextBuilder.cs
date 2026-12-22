using System;
using System.Collections.Generic;
using System.Text;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Sestaví text souboru mapy pro testy – terén (a povrch) se zadá funkcí
    /// „souřadnice → znak“, takže i mapa 1024 × 1024 je jeden řádek kódu.
    /// </summary>
    /// <remarks>
    /// Testy tak používají SKUTEČNÝ loader (<c>MapLoader.Parse</c>), ne nějakou
    /// zkratku, která by ho obcházela – testuje se přesně to, co pak běží ve hře.
    /// </remarks>
    public sealed class MapTextBuilder
    {
        /// <summary>Vytvoří stavitel mapy daných rozměrů (souš, tráva, jeden hráč v [1, 1]).</summary>
        public MapTextBuilder(int width, int height)
        {
            Width = width;
            Height = height;
        }

        /// <summary>Šířka v dlaždicích.</summary>
        public int Width { get; }

        /// <summary>Výška v dlaždicích.</summary>
        public int Height { get; }

        /// <summary>Název mapy.</summary>
        public string Name { get; set; } = "Testovací mapa";

        /// <summary>Znak terénu pro dlaždici (x, y). Výchozí: souš.</summary>
        public Func<int, int, char> Terrain { get; set; } = (x, y) => '.';

        /// <summary>Znak povrchu pro dlaždici (x, y), nebo null = sekce [visual.surface] chybí.</summary>
        public Func<int, int, char>? Surface { get; set; } = (x, y) => 'g';

        /// <summary>Výška ROHU (x, y) v cm, nebo null = sekce [visual.height] chybí (starší mapa).</summary>
        public Func<int, int, int>? CornerHeight { get; set; }

        /// <summary>Řádky sekce [starts] („hráč x y“); počet = počet hráčů.</summary>
        public List<string> Starts { get; } = new List<string> { "0 1 1" };

        /// <summary>Řádky sekce [deposits] („surovina x y množství“).</summary>
        public List<string> Deposits { get; } = new List<string>();

        /// <summary>Sestaví text mapy.</summary>
        public string Build()
        {
            var text = new StringBuilder();
            text.Append("# testovací mapa\n[map]\n");
            text.Append("name = ").Append(Name).Append('\n');
            text.Append("width = ").Append(Width).Append('\n');
            text.Append("height = ").Append(Height).Append('\n');
            text.Append("players = ").Append(Starts.Count).Append('\n');

            text.Append("\n[starts]\n");
            foreach (string line in Starts)
            {
                text.Append(line).Append('\n');
            }

            text.Append("\n[deposits]\n");
            foreach (string line in Deposits)
            {
                text.Append(line).Append('\n');
            }

            text.Append("\n[terrain]\n");
            AppendGrid(text, Terrain);

            if (CornerHeight != null)
            {
                text.Append("\n[visual.height]\n");
                for (int y = 0; y <= Height; y++)
                {
                    for (int x = 0; x <= Width; x++)
                    {
                        text.Append(CornerHeight(x, y)).Append(x < Width ? ' ' : '\n');
                    }
                }
            }

            if (Surface != null)
            {
                text.Append("\n[visual.surface]\n");
                AppendGrid(text, Surface);
            }

            return text.ToString();
        }

        private void AppendGrid(StringBuilder text, Func<int, int, char> cell)
        {
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    text.Append(cell(x, y));
                }

                text.Append('\n');
            }
        }
    }
}
