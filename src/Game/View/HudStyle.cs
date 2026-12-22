using Godot;
using Rts.Game.Logic;

namespace Rts.Game.View
{
    /// <summary>
    /// Společný vzhled HUD (úkoly 6.3, 6.4): písmo, pozadí panelů, pruhy, zástupné
    /// portréty a načítání ikon. Jedno místo, aby lišta, hlášky a panel výběru
    /// vypadaly stejně a vzhled šel měnit najednou (později téma Godotu, 6.7).
    /// </summary>
    public static class HudStyle
    {
        /// <summary>Velikost běžného písma HUD.</summary>
        public const int FontSize = 18;

        /// <summary>Velikost malého písma (statistiky, ceny).</summary>
        public const int SmallFontSize = 15;

        /// <summary>Tloušťka obrysu písma (čitelnost nad pestrým terénem).</summary>
        public const int FontOutline = 4;

        /// <summary>Okraj HUD od hrany obrazovky (px).</summary>
        public const int ScreenMargin = (int)HudLayout.Margin;

        /// <summary>Tloušťka rámečku portrétu v barvě hráče (px).</summary>
        private const int PortraitBorder = 3;

        /// <summary>Barva zástupné ikony, když obrázek chybí.</summary>
        private static readonly Color PlaceholderIconColor = new Color(0.5f, 0.5f, 0.5f);

        /// <summary>Pozadí prázdného pruhu.</summary>
        private static readonly Color BarBackground = new Color(0f, 0f, 0f, 0.7f);

        /// <summary>Popisek s písmem HUD (velikost, černý obrys); myš propouští.</summary>
        public static Label CreateLabel(int fontSize = FontSize)
        {
            var label = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", fontSize);
            label.AddThemeColorOverride("font_outline_color", Colors.Black);
            label.AddThemeConstantOverride("outline_size", FontOutline);
            return label;
        }

        /// <summary>Poloprůhledné tmavé pozadí panelu (vyšší <paramref name="alpha"/> = výraznější).</summary>
        public static StyleBoxFlat PanelStyle(float alpha = 0.65f)
        {
            var style = new StyleBoxFlat { BgColor = new Color(0.05f, 0.05f, 0.08f, alpha) };
            style.SetCornerRadiusAll(6);
            style.ContentMarginLeft = 10;
            style.ContentMarginRight = 10;
            style.ContentMarginTop = 4;
            style.ContentMarginBottom = 4;
            return style;
        }

        /// <summary>
        /// Vodorovný pruh (životy, mana, průběh) s hodnotou 0–1. Barvu výplně mění
        /// <see cref="SetBar"/>.
        /// </summary>
        public static ProgressBar CreateBar(float width, float height, Color fill)
        {
            var bar = new ProgressBar
            {
                MinValue = 0,
                MaxValue = 1,
                Step = 0,
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(width, height),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = BarBackground });
            bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = fill });
            return bar;
        }

        /// <summary>Nastaví hodnotu pruhu (0–1) a barvu výplně.</summary>
        public static void SetBar(ProgressBar bar, float fraction, Color fill)
        {
            bar.Value = fraction;
            if (bar.GetThemeStylebox("fill") is StyleBoxFlat style)
            {
                style.BgColor = fill;
            }
        }

        /// <summary>
        /// Zástupný portrét (úkol 6.4): čtverec v barvě typu, rámeček v barvě hráče
        /// a iniciály uprostřed. Myš propouští (kliká se na tlačítko kolem).
        /// </summary>
        public static Control CreatePortrait(Portrait portrait, int size)
        {
            var style = new StyleBoxFlat { BgColor = ToColor(portrait.Body), BorderColor = ToColor(portrait.Frame) };
            style.SetBorderWidthAll(PortraitBorder);
            style.SetCornerRadiusAll(4);
            // ShrinkBegin: v řádku vyšším než portrét zůstane portrét čtverec (kontejner
            // by ho jinak roztáhl na celou výšku panelu).
            var panel = new Panel
            {
                CustomMinimumSize = new Vector2(size, size),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            };
            panel.AddThemeStyleboxOverride("panel", style);

            Label initials = CreateLabel(System.Math.Max(10, size * 2 / 5));
            initials.Text = portrait.Initials;
            initials.HorizontalAlignment = HorizontalAlignment.Center;
            initials.VerticalAlignment = VerticalAlignment.Center;
            panel.AddChild(initials);
            initials.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            return panel;
        }

        /// <summary>
        /// Načte ikonu z projektu; chybí-li (překlep, neimportovaný obrázek), vrátí
        /// šedý čtverec a ohlásí varování – hra kvůli ikoně nespadne.
        /// </summary>
        public static Texture2D LoadIcon(string? path, int placeholderSize)
        {
            if (path != null && ResourceLoader.Exists(path) && ResourceLoader.Load<Texture2D>(path) is Texture2D texture)
            {
                return texture;
            }

            if (path != null)
            {
                GD.PushWarning("HUD: ikona nenalezena, použije se zástupná: " + path);
            }

            Image image = Image.CreateEmpty(placeholderSize, placeholderSize, false, Image.Format.Rgba8);
            image.Fill(PlaceholderIconColor);
            return ImageTexture.CreateFromImage(image);
        }

        /// <summary>Ikona jako ovládací prvek dané velikosti (obrázek se zmenší se zachováním poměru).</summary>
        public static TextureRect CreateIcon(Texture2D texture, int size) => new TextureRect
        {
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(size, size),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };

        /// <summary>Umístí prvek na místo z rozložení HUD (<see cref="HudLayout"/>).</summary>
        public static void Place(Control control, HudRect rect)
        {
            control.Position = new Vector2(rect.X, rect.Y);
            control.Size = new Vector2(rect.Width, rect.Height);
        }

        /// <summary>Převod barvy z logiky (bez Godotu) na barvu Godotu.</summary>
        public static Color ToColor(RgbColor color) => new Color(color.R, color.G, color.B);
    }
}
