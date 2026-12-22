using System;
using System.Collections.Generic;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Obraz minimapy (úkol 6.5): pole bajtů RGB, jeden pixel = jedna dlaždice mapy.
    /// Terén, mlha války, ložiska, budovy a jednotky v barvě hráče.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Technika „předpočítaný podklad“: barvy terénu se nemění, spočítají se jednou.
    /// Každé překreslení je jen podklad × mlha a přes něj značky objektů.
    /// </para>
    /// <para>
    /// Mlha války: minimapa ukazuje totéž, co hlavní obraz. Mlhu a seznam budov
    /// a ložisek dostane hotové (stejné, z jakých se kreslí mapa), na viditelnost
    /// jednotek se ptá <see cref="ViewerPerspective.IsUnitVisible"/>. Vlastní pravidla
    /// nemá, takže nemůže prozradit nic navíc.
    /// </para>
    /// <para>Stav simulace jen čte.</para>
    /// </remarks>
    public sealed class MinimapImage
    {
        /// <summary>Počet bajtů na pixel (formát RGB8).</summary>
        public const int BytesPerPixel = 3;

        /// <summary>Nejvyšší hodnota bajtu.</summary>
        private const float ByteMax = 255f;

        /// <summary>Jas povrchu pod neprůchozím terénem (skály jsou tmavé jako na mapě).</summary>
        private const float BlockedShade = 0.4f;

        /// <summary>Jas vyčerpaného ložiska.</summary>
        private const float DepletedShade = 0.4f;

        /// <summary>Barvy vody – odpovídají shaderu <c>water.gdshader</c>.</summary>
        private static readonly RgbColor ShallowColor = new RgbColor(0.40f, 0.70f, 0.78f);
        private static readonly RgbColor DeepColor = new RgbColor(0.06f, 0.17f, 0.38f);

        private readonly byte[] terrain;

        /// <summary>Připraví podklad pro mapu.</summary>
        /// <remarks>VÝKON: závisí na velikosti mapy – jednou při načtení.</remarks>
        public MinimapImage(Map map, MapSurfaceLayer surfaces)
        {
            Width = map.Width;
            Height = map.Height;
            terrain = new byte[Width * Height * BytesPerPixel];
            Pixels = new byte[terrain.Length];

            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    RgbColor surface = RgbColor.FromHex(surfaces.GetSurfaceDef(x, y).Color, PlayerPalette.Neutral);
                    RgbColor color = TerrainLooks.FromTerrainId(map.GetTerrainType(x, y).Id) switch
                    {
                        TerrainLook.ShallowWater => ShallowColor,
                        TerrainLook.DeepWater => DeepColor,
                        TerrainLook.Blocked => surface.Scale(BlockedShade),
                        _ => surface,
                    };
                    SetPixel(terrain, x, y, color);
                }
            }
        }

        /// <summary>Šířka obrazu = šířka mapy v dlaždicích.</summary>
        public int Width { get; }

        /// <summary>Výška obrazu = výška mapy v dlaždicích.</summary>
        public int Height { get; }

        /// <summary>Poslední vykreslený obraz (RGB8, po řádcích).</summary>
        public byte[] Pixels { get; }

        /// <summary>Barva pixelu dlaždice [x, y] v posledním obrazu (testy).</summary>
        public (byte R, byte G, byte B) GetPixel(int x, int y)
        {
            int i = ((y * Width) + x) * BytesPerPixel;
            return (Pixels[i], Pixels[i + 1], Pixels[i + 2]);
        }

        /// <summary>Překreslí obraz podle aktuálního stavu.</summary>
        /// <param name="world">Svět (jen čtení).</param>
        /// <param name="viewer">Pohled – rozhoduje, které jednotky jsou vidět.</param>
        /// <param name="fog">Mlha, bajt na dlaždici (<see cref="TerrainImages.FillFog"/>).</param>
        /// <param name="shownStatic">Budovy a ložiska nakreslené na mapě.</param>
        /// <param name="unitTiles">Strana značky jednotky v dlaždicích (<see cref="MinimapMath.MarkTiles"/>).</param>
        /// <param name="depositTiles">Nejmenší strana značky ložiska v dlaždicích.</param>
        /// <remarks>
        /// VÝKON: závisí na velikosti mapy (podklad × mlha pro každou dlaždici). Proto se
        /// volá jen několikrát za sekundu, ne každý snímek.
        /// </remarks>
        public void Render(World world, ViewerPerspective viewer, byte[] fog, IReadOnlyList<StaticObjectInfo> shownStatic, int unitTiles, int depositTiles)
        {
            if (fog.Length != Width * Height)
            {
                throw new ArgumentException("Pole mlhy má špatnou velikost.", nameof(fog));
            }

            for (int tile = 0, i = 0; tile < fog.Length; tile++, i += BytesPerPixel)
            {
                int light = fog[tile];
                Pixels[i] = (byte)(terrain[i] * light / TerrainImages.FogVisible);
                Pixels[i + 1] = (byte)(terrain[i + 1] * light / TerrainImages.FogVisible);
                Pixels[i + 2] = (byte)(terrain[i + 2] * light / TerrainImages.FogVisible);
            }

            // Pořadí vrstev: ložiska, budovy, jednotky – důležitější překryje méně důležité.
            foreach (StaticObjectInfo info in shownStatic)
            {
                if (info.Kind == KnownObjectKind.Deposit)
                {
                    TileCoord center = info.CenterTile;
                    float light = fog[(center.Y * Width) + center.X] / ByteMax;
                    RgbColor color = RgbColor.FromHex(info.Visual.Color, PlayerPalette.Neutral);
                    DrawObject(info, depositTiles, color.Scale(info.Depleted ? light * DepletedShade : light));
                }
            }

            foreach (StaticObjectInfo info in shownStatic)
            {
                if (info.Kind == KnownObjectKind.Building)
                {
                    // Budovy mají plnou barvu i v mlze: na minimapě jde o to, čí jsou.
                    DrawObject(info, unitTiles, PlayerPalette.Get(info.OwnerId));
                }
            }

            foreach (Entity unit in world.Entities)
            {
                if (viewer.IsUnitVisible(world, unit))
                {
                    TileCoord tile = TileCoord.FromPosition(unit.Position);
                    FillCentered(tile.X, tile.Y, unitTiles, unitTiles, PlayerPalette.Get(unit.OwnerId));
                }
            }
        }

        /// <summary>Budova / ložisko ve skutečné velikosti, nejméně však <paramref name="minTiles"/>.</summary>
        private void DrawObject(StaticObjectInfo info, int minTiles, RgbColor color)
        {
            TileCoord center = info.CenterTile;
            FillCentered(center.X, center.Y, Math.Max(info.Width, minTiles), Math.Max(info.Height, minTiles), color);
        }

        /// <summary>Vyplní obdélník kolem dlaždice, oříznutý na mapu.</summary>
        private void FillCentered(int centerX, int centerY, int width, int height, RgbColor color)
        {
            int left = centerX - (width / 2);
            int top = centerY - (height / 2);
            for (int y = Math.Max(0, top); y < Math.Min(Height, top + height); y++)
            {
                for (int x = Math.Max(0, left); x < Math.Min(Width, left + width); x++)
                {
                    SetPixel(Pixels, x, y, color);
                }
            }
        }

        private void SetPixel(byte[] target, int x, int y, RgbColor color)
        {
            int i = ((y * Width) + x) * BytesPerPixel;
            target[i] = (byte)(color.R * ByteMax);
            target[i + 1] = (byte)(color.G * ByteMax);
            target[i + 2] = (byte)(color.B * ByteMax);
        }
    }
}
