using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Rts.Sim.Data;

namespace Rts.Tools.MapGenerator
{
    /// <summary>
    /// „Plátno“ pro kreslení mapy: mřížka terénu, startovní pozice a ložiska.
    /// Povrch (grafická vrstva) se odvodí z terénu až při zápisu.
    /// </summary>
    /// <remarks>
    /// Nástroj NENÍ simulace – smí používat <c>double</c> i <c>Math.Sin</c>.
    /// Determinismus tu není potřeba: výsledné soubory se commitují do gitu
    /// a hra čte vždy je, generátor se pouští jen ručně.
    /// Znaky terénu a povrchů musí odpovídat <c>data/movement.json</c>
    /// a <c>data/surfaces.json</c>; nesoulad odhalí kontrola po zápisu (Program).
    /// </remarks>
    internal sealed class MapCanvas
    {
        /// <summary>Znak souše.</summary>
        public const char Land = '.';

        /// <summary>Znak neprůchozího terénu.</summary>
        public const char Blocked = '#';

        /// <summary>Znak mělké vody.</summary>
        public const char Shallow = '~';

        /// <summary>Znak hluboké vody.</summary>
        public const char Deep = 'W';

        /// <summary>Povrch: tráva.</summary>
        public const char Grass = 'g';

        /// <summary>Povrch: poušť (písek).</summary>
        public const char Desert = 's';

        /// <summary>Povrch: hlína.</summary>
        public const char Dirt = 'd';

        /// <summary>Povrch: sníh.</summary>
        public const char Snow = 'n';

        /// <summary>Povrch: kamení.</summary>
        public const char Rocks = 'r';

        /// <summary>Povrch: bahno.</summary>
        public const char Mud = 'm';

        /// <summary>Do jaké vzdálenosti od vody je na souši písečná pláž.</summary>
        private const int BeachTiles = 2;

        /// <summary>Do jaké vzdálenosti od skal je na souši hlína.</summary>
        private const int RockSkirtTiles = 1;

        /// <summary>Poloměr udusané hlíny kolem startovní pozice (jen vzhled).</summary>
        private const int BaseDirtRadius = 9;

        private readonly char[] terrain;
        private readonly char[]? surfaceOverride;
        private readonly List<string> depositLines = new List<string>();
        private readonly SortedDictionary<int, (int X, int Y)> starts = new SortedDictionary<int, (int X, int Y)>();
        private readonly HashSet<(int X, int Y)> depositTiles = new HashSet<(int X, int Y)>();
        private readonly MovementRules movement;

        /// <summary>Vytvoří plátno vyplněné souší.</summary>
        /// <param name="width">Šířka v dlaždicích.</param>
        /// <param name="height">Výška v dlaždicích.</param>
        /// <param name="movement">Pravidla pohybu – převod znaků terénu na id (povolený terén ložisek).</param>
        public MapCanvas(int width, int height, MovementRules movement)
        {
            this.movement = movement;
            Width = width;
            Height = height;
            terrain = new char[width * height];
            surfaceOverride = new char[width * height];
            Array.Fill(terrain, Land);
        }

        /// <summary>Šířka v dlaždicích.</summary>
        public int Width { get; }

        /// <summary>Výška v dlaždicích.</summary>
        public int Height { get; }

        /// <summary>Vrátí terén dlaždice.</summary>
        public char Get(int x, int y) => terrain[y * Width + x];

        /// <summary>Nastaví terén dlaždice (mimo mapu se ignoruje).</summary>
        public void Set(int x, int y, char value)
        {
            if (x >= 0 && y >= 0 && x < Width && y < Height)
            {
                terrain[y * Width + x] = value;
            }
        }

        /// <summary>Vyplní kruh se středem v CENTRU dlaždice (cx, cy).</summary>
        public void Disc(int cx, int cy, int radius, char value)
        {
            for (int y = cy - radius; y <= cy + radius; y++)
            {
                for (int x = cx - radius; x <= cx + radius; x++)
                {
                    int dx = x - cx;
                    int dy = y - cy;
                    if (dx * dx + dy * dy <= radius * radius)
                    {
                        Set(x, y, value);
                    }
                }
            }
        }

        /// <summary>
        /// Vyplní kruh se středem v libovolném bodě (souvislé souřadnice:
        /// střed dlaždice (x, y) je (x + 0,5; y + 0,5)). Kruh se středem
        /// (Width/2; Height/2) je přesně souměrný podle středu mapy.
        /// </summary>
        public void DiscAt(double cx, double cy, double radius, char value)
        {
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    double dx = x + 0.5 - cx;
                    double dy = y + 0.5 - cy;
                    if (dx * dx + dy * dy <= radius * radius)
                    {
                        terrain[y * Width + x] = value;
                    }
                }
            }
        }

        /// <summary>Nastaví povrch dlaždice natvrdo (přebije odvození z terénu).</summary>
        public void SetSurface(int x, int y, char surface)
        {
            if (x >= 0 && y >= 0 && x < Width && y < Height)
            {
                surfaceOverride![y * Width + x] = surface;
            }
        }

        /// <summary>
        /// Překopíruje horní polovinu mapy otočenou o 180° do dolní poloviny
        /// (bodová symetrie podle středu). Mapa pro 2 hráče je tak pro oba spravedlivá.
        /// </summary>
        public void MirrorTopHalfToBottom()
        {
            for (int y = 0; y < Height / 2; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    int mx = Width - 1 - x;
                    int my = Height - 1 - y;
                    terrain[my * Width + mx] = terrain[y * Width + x];
                    surfaceOverride![my * Width + mx] = surfaceOverride[y * Width + x];
                }
            }
        }

        /// <summary>Přidá startovní pozici hráče.</summary>
        public void AddStart(int player, int x, int y)
        {
            starts.Add(player, (x, y));
        }

        /// <summary>Id typu terénu dlaždice podle <c>movement.json</c>.</summary>
        public string TerrainId(int x, int y)
        {
            return movement.TryGetTerrainBySymbol(Get(x, y), out int index)
                ? movement.TerrainTypes[index].Id
                : throw new InvalidOperationException("Neznámý znak terénu \"" + Get(x, y) + "\".");
        }

        /// <summary>True, pokud dlaždice leží na mapě, není na ní ložisko ani start.</summary>
        public bool IsFree(int x, int y)
        {
            return x >= 0 && y >= 0 && x < Width && y < Height
                && !depositTiles.Contains((x, y)) && !starts.ContainsValue((x, y));
        }

        /// <summary>
        /// Najde dlaždici nejblíž (x, y) do vzdálenosti <paramref name="maxRadius"/>,
        /// která splňuje <paramref name="predicate"/>. Při shodě vzdálenosti
        /// vyhraje první po řádcích. Když žádná není, vyhodí výjimku (chyba generátoru).
        /// </summary>
        public (int X, int Y) FindNearest(int x, int y, int maxRadius, Func<int, int, bool> predicate)
        {
            (int X, int Y) best = (-1, -1);
            int bestDistance = int.MaxValue;
            for (int ty = y - maxRadius; ty <= y + maxRadius; ty++)
            {
                for (int tx = x - maxRadius; tx <= x + maxRadius; tx++)
                {
                    int distance = ((tx - x) * (tx - x)) + ((ty - y) * (ty - y));
                    if (distance < bestDistance && tx >= 0 && ty >= 0 && tx < Width && ty < Height && predicate(tx, ty))
                    {
                        best = (tx, ty);
                        bestDistance = distance;
                    }
                }
            }

            return bestDistance != int.MaxValue
                ? best
                : throw new InvalidOperationException("U [" + x + ", " + y + "] není vhodná dlaždice.");
        }

        /// <summary>
        /// True, pokud některý z 8 sousedů dlaždice má terén <paramref name="a"/>
        /// nebo <paramref name="b"/> (mimo mapu se nepočítá).
        /// </summary>
        public bool HasNeighbour(int x, int y, char a, char b)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx;
                    int ny = y + dy;
                    if ((dx != 0 || dy != 0) && nx >= 0 && ny >= 0 && nx < Width && ny < Height && (Get(nx, ny) == a || Get(nx, ny) == b))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Přidá ložisko typu <paramref name="type"/> s levým horním rohem (x, y).
        /// Kontroluje, že CELÉ leží na povoleném terénu (<c>allowed_terrain</c>)
        /// a nepřekrývá jiné ložisko ani start – chyba generátoru se tak ukáže
        /// hned, ne až při validaci mapy.
        /// </summary>
        public void AddDeposit(DepositTypeDef type, int x, int y)
        {
            for (int ty = y; ty < y + type.Height; ty++)
            {
                for (int tx = x; tx < x + type.Width; tx++)
                {
                    if (tx < 0 || ty < 0 || tx >= Width || ty >= Height || !type.AllowsTerrain(TerrainId(tx, ty)))
                    {
                        throw new InvalidOperationException("Ložisko " + type.Id + " na [" + x + ", " + y + "] neleží celé na povoleném terénu.");
                    }

                    if (starts.ContainsValue((tx, ty)) || !depositTiles.Add((tx, ty)))
                    {
                        throw new InvalidOperationException("Ložisko " + type.Id + " na [" + x + ", " + y + "] se překrývá se startem nebo jiným ložiskem.");
                    }
                }
            }

            depositLines.Add(type.Id + " " + x.ToString(CultureInfo.InvariantCulture) + " " + y.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Zapíše mapu do souboru ve formátu <c>data/maps/README.md</c>
        /// (konce řádků LF, kódování UTF-8 bez BOM).
        /// </summary>
        public void Write(string path, string name, IEnumerable<string> comments)
        {
            var text = new StringBuilder();
            foreach (string comment in comments)
            {
                text.Append("# ").Append(comment).Append('\n');
            }

            text.Append('\n');
            text.Append("[map]\n");
            text.Append("name = ").Append(name).Append('\n');
            text.Append("width = ").Append(Width.ToString(CultureInfo.InvariantCulture)).Append('\n');
            text.Append("height = ").Append(Height.ToString(CultureInfo.InvariantCulture)).Append('\n');
            text.Append("players = ").Append(starts.Count.ToString(CultureInfo.InvariantCulture)).Append('\n');

            text.Append("\n[starts]\n# hráč x y\n");
            foreach (KeyValuePair<int, (int X, int Y)> start in starts)
            {
                text.Append(start.Key.ToString(CultureInfo.InvariantCulture)).Append(' ')
                    .Append(start.Value.X.ToString(CultureInfo.InvariantCulture)).Append(' ')
                    .Append(start.Value.Y.ToString(CultureInfo.InvariantCulture)).Append('\n');
            }

            text.Append("\n[deposits]\n# typ x y (levý horní roh; typy a množství v data/deposits.json)\n");
            foreach (string line in depositLines)
            {
                text.Append(line).Append('\n');
            }

            text.Append("\n[terrain]\n");
            AppendGrid(text, terrain);

            text.Append("\n[visual.surface]\n");
            AppendGrid(text, DeriveSurface());

            File.WriteAllText(path, text.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private void AppendGrid(StringBuilder text, char[] grid)
        {
            for (int y = 0; y < Height; y++)
            {
                text.Append(grid, y * Width, Width).Append('\n');
            }
        }

        /// <summary>
        /// Odvodí povrch z terénu: skály → kamení, voda → bahno (hluboká)
        /// a písek (mělká), souš u vody → pláž, u skal → hlína, kolem startů
        /// hlína, jinak tráva. Ruční přepisy (<see cref="SetSurface"/>) mají přednost.
        /// </summary>
        private char[] DeriveSurface()
        {
            var surface = new char[Width * Height];
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    int index = y * Width + x;
                    char t = terrain[index];
                    char manual = surfaceOverride![index];
                    surface[index] = t switch
                    {
                        Blocked => Rocks,
                        Deep => Mud,
                        Shallow => Desert,
                        _ when IsNear(x, y, BeachTiles, Shallow, Deep) => Desert,
                        _ when IsNear(x, y, RockSkirtTiles, Blocked, Blocked) => Dirt,
                        _ when IsNearStart(x, y) => Dirt,
                        _ when manual != '\0' => manual,
                        _ => Grass,
                    };
                }
            }

            return surface;
        }

        private bool IsNear(int x, int y, int radius, char a, char b)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int nx = x + dx;
                    int ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < Width && ny < Height)
                    {
                        char t = terrain[ny * Width + nx];
                        if (t == a || t == b)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private bool IsNearStart(int x, int y)
        {
            foreach (KeyValuePair<int, (int X, int Y)> start in starts)
            {
                int dx = x - start.Value.X;
                int dy = y - start.Value.Y;
                if (dx * dx + dy * dy <= BaseDirtRadius * BaseDirtRadius)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
