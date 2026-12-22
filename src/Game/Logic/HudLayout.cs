using System;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Rozložení HUD: kam na obrazovce patří která část (lišta surovin, hlášky, panel
    /// výběru, minimapa, nápověda, ladicí panel). Části se NIKDY nepřekrývají.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Princip: místo všech částí se počítá NAJEDNOU a na jednom místě z velikosti okna.
    /// Kdyby si každý uzel volil polohu sám (kotvy v Godotu), nikdo by nehlídal, že se
    /// dva uzly nepotkají – tak se nápověda úkolu 6.2 kreslila přes panel výběru z 6.4.
    /// Protože je to čistá funkce bez Godotu, testy ověří všechna běžná rozlišení.
    /// </para>
    /// <para>
    /// Panel výběru má pevnou velikost pro VŠECHNY druhy výběru (jednotka, víc
    /// jednotek, budova): při změně výběru nic neposkakuje a pod kurzorem zůstává totéž.
    /// Velikost je zvolená podle nejnáročnějšího obsahu; že se do ní opravdu všechno
    /// vejde, ověřuje kontrola v okně (<c>--hud-check</c>).
    /// </para>
    /// </remarks>
    public sealed class HudLayout
    {
        /// <summary>Okraj HUD od hrany obrazovky a mezera mezi částmi (px).</summary>
        public const float Margin = 8;

        /// <summary>Nejmenší podporovaná velikost okna; menší okno hra nedovolí.</summary>
        public const int MinScreenWidth = 1152;

        /// <summary>Nejmenší podporovaná výška okna.</summary>
        public const int MinScreenHeight = 648;

        /// <summary>Šířka panelu výběru (px) – stejná pro každý druh výběru.</summary>
        public const float PanelWidth = 880;

        /// <summary>Výška panelu výběru (px) – stejná pro každý druh výběru.</summary>
        public const float PanelHeight = 168;

        /// <summary>Výška pásu horní lišty surovin (px).</summary>
        public const float ResourceBarHeight = 40;

        /// <summary>Šířka sloupce hlášek (px); delší hláška se zalomí.</summary>
        public const float MessagesWidth = 440;

        /// <summary>Kde začínají hlášky – podíl výšky obrazovky (na nízkém okně výš).</summary>
        private const float MessagesTopFraction = 0.35f;

        /// <summary>Nejmenší výška sloupce hlášek: šest jednořádkových hlášek (px).</summary>
        private const float MessagesMinHeight = 230;

        /// <summary>Strana čtverce minimapy: podíl výšky obrazovky a meze (px).</summary>
        private const float MinimapFraction = 0.25f;
        private const float MinimapMinSide = 200;
        private const float MinimapMaxSide = 340;

        /// <summary>Velikost řádku nápovědy (dva řádky textu).</summary>
        private const float HintWidth = 680;
        private const float HintHeight = 52;

        /// <summary>Šířka ladicího panelu F3 (px).</summary>
        private const float DebugWidth = 380;

        private HudLayout(float width, float height)
        {
            Screen = new HudRect(0, 0, width, height);
            ResourceBar = new HudRect(Margin, Margin, width - (2 * Margin), ResourceBarHeight);

            // Minimapa: levý dolní roh. Smí zabrat jen šířku, kterou nechá panel výběru.
            float room = width - PanelWidth - (3 * Margin);
            float side = MathF.Floor(Math.Clamp(height * MinimapFraction, MinimapMinSide, MinimapMaxSide));
            side = Math.Max(MinimapMinSide, Math.Min(side, room));
            Minimap = new HudRect(Margin, height - Margin - side, side, side);

            // Panel výběru: uprostřed dole; na užší obrazovce se odsune doprava od minimapy.
            float panelX = MathF.Floor(Math.Max((width - PanelWidth) / 2f, Minimap.Right + Margin));
            SelectionPanel = new HudRect(panelX, height - Margin - PanelHeight, PanelWidth, PanelHeight);

            // Hlášky: vlevo NAD minimapou. Na nízkém okně by mezi 35 % výšky a minimapou
            // nebylo dost místa – sloupec se pak posune nahoru.
            float messagesBottom = Minimap.Y - Margin;
            float messagesTop = MathF.Floor(Math.Min(height * MessagesTopFraction, messagesBottom - MessagesMinHeight));
            Messages = new HudRect(Margin, messagesTop, MessagesWidth, messagesBottom - messagesTop);

            // Nápověda: těsně nad panelem výběru, uprostřed; hláškám uhne doprava
            // (sloupec hlášek je širší než minimapa, takže uhne i jí).
            float hintBottom = SelectionPanel.Y - Margin;
            float hintX = Math.Max(MathF.Floor((width - HintWidth) / 2f), Messages.Right + Margin);
            Hint = new HudRect(hintX, hintBottom - HintHeight, HintWidth, HintHeight);

            // Ladicí panel: vpravo nahoře pod lištou, končí nad nápovědou.
            float debugTop = ResourceBar.Bottom + Margin;
            DebugPanel = new HudRect(width - Margin - DebugWidth, debugTop, DebugWidth, Hint.Y - Margin - debugTop);
        }

        /// <summary>Celá obrazovka.</summary>
        public HudRect Screen { get; }

        /// <summary>Pás horní lišty surovin (lišta je v něm vystředěná).</summary>
        public HudRect ResourceBar { get; }

        /// <summary>Sloupec hlášek vlevo.</summary>
        public HudRect Messages { get; }

        /// <summary>Panel vybraných objektů dole uprostřed.</summary>
        public HudRect SelectionPanel { get; }

        /// <summary>Čtverec minimapy v levém dolním rohu.</summary>
        public HudRect Minimap { get; }

        /// <summary>Nápověda režimu (útok za pohybu, stavba) a důvod odmítnutí.</summary>
        public HudRect Hint { get; }

        /// <summary>Ladicí panel F3.</summary>
        public HudRect DebugPanel { get; }

        /// <summary>
        /// Rozložení pro velikost okna. Menší okno než minimum se počítá jako minimum
        /// (HUD by přečníval, ale části se ani tak nepřekryjí).
        /// </summary>
        public static HudLayout For(float width, float height)
            => new HudLayout(Math.Max(width, MinScreenWidth), Math.Max(height, MinScreenHeight));
    }
}
