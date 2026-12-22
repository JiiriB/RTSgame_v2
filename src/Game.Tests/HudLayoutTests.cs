using System.Collections.Generic;
using Rts.Game.Logic;
using Xunit;

namespace Rts.Game.Tests
{
    /// <summary>
    /// Testy rozložení HUD (<see cref="HudLayout"/>): části se nikdy nepřekrývají a panel
    /// výběru má jedinou velikost. Skutečné velikosti textů v Godotu ověřuje <c>--hud-check</c>.
    /// </summary>
    public class HudLayoutTests
    {
        private static List<(string Name, HudRect Rect)> Parts(HudLayout layout) => new List<(string, HudRect)>
        {
            ("lišta", layout.ResourceBar),
            ("hlášky", layout.Messages),
            ("panel", layout.SelectionPanel),
            ("minimapa", layout.Minimap),
            ("nápověda", layout.Hint),
            ("ladění", layout.DebugPanel),
        };

        /// <summary>
        /// Pro každou velikost okna (i mezi běžnými rozlišeními – okno jde táhnout myší)
        /// jsou všechny části na obrazovce, mají kladnou velikost a žádné dvě se nepřekrývají.
        /// </summary>
        [Fact]
        public void Parts_NeverOverlap_AtAnySupportedSize()
        {
            for (int width = HudLayout.MinScreenWidth; width <= 3840; width += 37)
            {
                for (int height = HudLayout.MinScreenHeight; height <= 2160; height += 31)
                {
                    HudLayout layout = HudLayout.For(width, height);
                    List<(string Name, HudRect Rect)> parts = Parts(layout);
                    for (int a = 0; a < parts.Count; a++)
                    {
                        Assert.True(parts[a].Rect.Width > 0 && parts[a].Rect.Height > 0, width + "×" + height + ": " + parts[a]);
                        Assert.True(layout.Screen.Contains(parts[a].Rect), width + "×" + height + ": mimo obrazovku " + parts[a]);
                        for (int b = a + 1; b < parts.Count; b++)
                        {
                            Assert.False(parts[a].Rect.Overlaps(parts[b].Rect), width + "×" + height + ": " + parts[a] + " × " + parts[b]);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Panel výběru má stejnou velikost při každém rozlišení a na širší obrazovce je
        /// přesně uprostřed; na nejužší se odsune doprava, aby se vešla minimapa.
        /// </summary>
        [Fact]
        public void SelectionPanel_HasOneSize()
        {
            foreach ((int width, int height) in new[] { (1152, 648), (1280, 720), (1920, 1080), (3840, 2160) })
            {
                HudRect panel = HudLayout.For(width, height).SelectionPanel;
                Assert.Equal(HudLayout.PanelWidth, panel.Width);
                Assert.Equal(HudLayout.PanelHeight, panel.Height);
            }

            Assert.Equal(1920 / 2f, HudLayout.For(1920, 1080).SelectionPanel.X + (HudLayout.PanelWidth / 2f));
            Assert.True(HudLayout.For(1152, 648).SelectionPanel.X + (HudLayout.PanelWidth / 2f) > 1152 / 2f);
        }

        /// <summary>
        /// Minimapa je v levém dolním rohu a hlášky celé nad ní (rozhodnuto 12/2026);
        /// i na nejnižším okně zbude místo na šest řádků hlášek.
        /// </summary>
        [Fact]
        public void Minimap_IsBottomLeft_MessagesAboveIt()
        {
            foreach ((int width, int height) in new[] { (1152, 648), (1600, 900), (3840, 2160) })
            {
                HudLayout layout = HudLayout.For(width, height);
                Assert.Equal(HudLayout.Margin, layout.Minimap.X);
                Assert.Equal(height - HudLayout.Margin, layout.Minimap.Bottom);
                Assert.True(layout.Messages.Bottom < layout.Minimap.Y);
                Assert.True(layout.Messages.Height >= 230);
            }
        }

        /// <summary>Překryv pozná společnou plochu, dotyk hranou ne – jinak by test výše nic neznamenal.</summary>
        [Fact]
        public void HudRect_OverlapAndTouch()
        {
            var rect = new HudRect(10, 10, 20, 20);
            Assert.True(rect.Overlaps(new HudRect(29, 29, 5, 5)));
            Assert.False(rect.Overlaps(new HudRect(30, 10, 5, 5)));
            Assert.False(rect.Overlaps(new HudRect(10, 30, 5, 5)));
        }
    }
}
