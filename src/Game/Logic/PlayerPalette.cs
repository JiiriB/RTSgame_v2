using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Barvy hráčů (kroužek pod jednotkou, podstava budovy).
    /// </summary>
    /// <remarks>
    /// PROVIZORNÍ: barvu si hráč vybere v nastavení zápasu (úkol 6.6); do té doby
    /// má hráč s číslem N N-tou barvu z tabulky. Barva se nikdy nedostane
    /// do simulace – je to jen vzhled.
    /// </remarks>
    public static class PlayerPalette
    {
        /// <summary>Osm dobře rozlišitelných barev (jedna na každý start mapy pro 8 hráčů).</summary>
        private static readonly RgbColor[] Colors =
        {
            new RgbColor(0.15f, 0.45f, 0.95f), // modrá
            new RgbColor(0.90f, 0.15f, 0.15f), // červená
            new RgbColor(0.10f, 0.75f, 0.25f), // zelená
            new RgbColor(0.95f, 0.80f, 0.10f), // žlutá
            new RgbColor(0.60f, 0.25f, 0.85f), // fialová
            new RgbColor(0.95f, 0.50f, 0.10f), // oranžová
            new RgbColor(0.10f, 0.80f, 0.85f), // tyrkysová
            new RgbColor(0.95f, 0.45f, 0.75f), // růžová
        };

        /// <summary>Barva neutrálních objektů (ložiska, neplatný hráč).</summary>
        public static readonly RgbColor Neutral = new RgbColor(0.6f, 0.6f, 0.6f);

        /// <summary>Barva hráče <paramref name="playerId"/>.</summary>
        public static RgbColor Get(int playerId)
            => World.IsValidPlayer(playerId) && playerId < Colors.Length ? Colors[playerId] : Neutral;
    }
}
