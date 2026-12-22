using System;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Převody mezi pixely minimapy a mapou (úkol 6.5), bez Godotu.
    /// </summary>
    /// <remarks>
    /// Mapa se do čtverce minimapy vejde celá se zachovaným poměrem stran („letterbox“):
    /// nečtvercová mapa nechá po stranách prázdný pruh. Oba směry převodu používají
    /// stejný obdélník <see cref="FitMap"/>, takže klik míří přesně tam, co hráč vidí.
    /// </remarks>
    public static class MinimapMath
    {
        /// <summary>Největší obdélník s poměrem stran mapy, vystředěný v ploše <paramref name="width"/> × <paramref name="height"/>.</summary>
        public static HudRect FitMap(float width, float height, int mapWidth, int mapHeight)
        {
            float scale = Math.Min(width / mapWidth, height / mapHeight);
            float w = mapWidth * scale;
            float h = mapHeight * scale;
            return new HudRect((width - w) / 2f, (height - h) / 2f, w, h);
        }

        /// <summary>
        /// Bod mapy (v dlaždicích) pod pixelem minimapy. Pixel mimo obraz mapy se
        /// ořízne na její okraj – tažení myší ven z minimapy kameru jen dovede ke kraji.
        /// </summary>
        public static (float X, float Z) ToMap(float pixelX, float pixelY, HudRect image, int mapWidth, int mapHeight)
            => (Math.Clamp((pixelX - image.X) / image.Width, 0f, 1f) * mapWidth,
                Math.Clamp((pixelY - image.Y) / image.Height, 0f, 1f) * mapHeight);

        /// <summary>Pixel minimapy pro bod mapy (neořezává – obrys pohledu smí přečnívat).</summary>
        public static (float X, float Y) ToPixel(float x, float z, HudRect image, int mapWidth, int mapHeight)
            => (image.X + (x / mapWidth * image.Width), image.Y + (z / mapHeight * image.Height));

        /// <summary>
        /// Strana značky v dlaždicích, aby na obrazovce měla aspoň <paramref name="pixels"/>
        /// pixelů. Na mapě 512 × 512 připadá na pixel minimapy víc dlaždic – jednotka
        /// nakreslená jako jediná dlaždice by se při zmenšení ztratila.
        /// </summary>
        public static int MarkTiles(float pixels, HudRect image, int mapWidth)
            => Math.Max(1, (int)MathF.Ceiling(pixels * mapWidth / image.Width));
    }
}
