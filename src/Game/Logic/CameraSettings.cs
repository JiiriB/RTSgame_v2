namespace Rts.Game.Logic
{
    /// <summary>
    /// Nastavení RTS kamery (úkol 6.1). Čistě lokální – kamera není ve stavu
    /// simulace, v hashi, v uložené hře ani v replayi; každý hráč má vlastní.
    /// </summary>
    /// <remarks>
    /// PROVIZORNÍ hodnoty. Menu nastavení (úkol 6.7) je bude načítat
    /// z <c>user://settings.cfg</c> – proto jsou v samostatné třídě a ne
    /// rozházené jako konstanty po kódu kamery.
    /// </remarks>
    public sealed class CameraSettings
    {
        /// <summary>Sklon kamery od vodorovné roviny ve stupních (rozhodnuto 12/2026: 55°, bez otáčení).</summary>
        public float PitchDegrees { get; init; } = 55f;

        /// <summary>Nejnižší výška kamery nad terénem (největší přiblížení) v dlaždicích. PROVIZORNÍ.</summary>
        public float MinHeight { get; init; } = 10f;

        /// <summary>Nejvyšší výška kamery (největší oddálení) v dlaždicích. PROVIZORNÍ.</summary>
        public float MaxHeight { get; init; } = 70f;

        /// <summary>Výška kamery na začátku zápasu. PROVIZORNÍ.</summary>
        public float StartHeight { get; init; } = 28f;

        /// <summary>Jeden „cvak“ kolečka změní výšku tolikrát (exponenciální zoom).</summary>
        public float ZoomStepFactor { get; init; } = 1.15f;

        /// <summary>Jak rychle se skutečná výška blíží cílové (plynulý zoom), za sekundu.</summary>
        public float ZoomSmoothing { get; init; } = 12f;

        /// <summary>Rychlost posunu klávesami a u okraje v dlaždicích za sekundu při <see cref="ReferenceHeight"/>.</summary>
        public float PanSpeed { get; init; } = 32f;

        /// <summary>Výška, pro kterou platí <see cref="PanSpeed"/>; výš se posouvá úměrně rychleji.</summary>
        public float ReferenceHeight { get; init; } = 28f;

        /// <summary>Posun myší u okraje obrazovky (vypínatelný v nastavení 6.7).</summary>
        public bool EdgeScrollEnabled { get; init; } = true;

        /// <summary>Šířka pásu u okraje obrazovky, kde myš posouvá kameru, v pixelech.</summary>
        public int EdgeMarginPixels { get; init; } = 6;
    }
}
