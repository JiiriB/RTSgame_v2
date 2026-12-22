using System.Collections.Generic;
using Godot;
using Rts.Game.Logic;

namespace Rts.Game.View
{
    /// <summary>
    /// Okamžitá odezva ovládání (úkol 6.2): značka rozkazu na zemi, obdélník výběru,
    /// průhledný „duch“ budovy v režimu stavby a řádek nápovědy dole na obrazovce.
    /// </summary>
    /// <remarks>
    /// Příkaz se kvůli zpoždění (<see cref="CommandSettings"/>) vykoná až o krok později,
    /// ale hráč musí hned vědět, že klik zabral – proto značka vznikne v okamžiku
    /// kliknutí, nezávisle na simulaci. Zvuk odezvy přijde se zvukovými assety.
    /// </remarks>
    public partial class InputFeedback : Node3D
    {
        /// <summary>Jak dlouho značka rozkazu žije (s).</summary>
        private const float MarkerLifetime = 0.6f;

        /// <summary>Počáteční průměr značky v dlaždicích (zmenšuje se k nule).</summary>
        private const float MarkerSize = 1.6f;

        /// <summary>Tloušťka značky a výška nad terénem (nad vodou).</summary>
        private const float MarkerThickness = 0.05f;
        private const float MarkerHeight = 0.06f;

        /// <summary>Průhlednost ducha budovy.</summary>
        private const float GhostAlpha = 0.45f;

        /// <summary>Výška ducha budovy.</summary>
        private const float GhostHeight = 1.2f;

        private static readonly Color ValidGhost = new Color(0.2f, 1f, 0.3f, GhostAlpha);
        private static readonly Color InvalidGhost = new Color(1f, 0.2f, 0.2f, GhostAlpha);
        private static readonly Color BoxFill = new Color(0.3f, 1f, 0.3f, 0.12f);
        private static readonly Color BoxBorder = new Color(0.3f, 1f, 0.3f, 0.9f);

        private readonly List<(Vector3 Position, RgbColor Color, float Age)> markers = new List<(Vector3, RgbColor, float)>();
        private ShapeBatch markerBatch = null!;
        private MeshInstance3D ghost = null!;
        private StandardMaterial3D ghostMaterial = null!;
        private Panel box = null!;
        private Label hint = null!;

        /// <summary>Vytvoří uzly odezvy.</summary>
        public override void _Ready()
        {
            var material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                VertexColorIsSrgb = true,
            };
            markerBatch = new ShapeBatch(new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 16 }, material);
            AddChild(markerBatch.Node);

            ghostMaterial = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = ValidGhost,
            };
            ghost = new MeshInstance3D { Mesh = new BoxMesh { Size = Vector3.One }, MaterialOverride = ghostMaterial, Visible = false };
            AddChild(ghost);

            var layer = new CanvasLayer();
            AddChild(layer);
            var style = new StyleBoxFlat { BgColor = BoxFill, BorderColor = BoxBorder };
            style.SetBorderWidthAll(1);
            box = new Panel { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
            box.AddThemeStyleboxOverride("panel", style);
            layer.AddChild(box);

            hint = new Label
            {
                Visible = false,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            hint.AddThemeColorOverride("font_outline_color", Colors.Black);
            hint.AddThemeConstantOverride("outline_size", 4);
            layer.AddChild(hint);
        }

        /// <summary>Značka rozkazu v místě <paramref name="position"/> v barvě podle druhu.</summary>
        public void AddMarker(Vector3 position, OrderKind kind)
        {
            if (kind != OrderKind.None)
            {
                markers.Add((position, ColorOf(kind), 0f));
            }
        }

        /// <summary>Ukáže obdélník výběru mezi dvěma body obrazovky.</summary>
        public void ShowBox(Vector2 from, Vector2 to)
        {
            box.Visible = true;
            box.Position = new Vector2(Mathf.Min(from.X, to.X), Mathf.Min(from.Y, to.Y));
            box.Size = (to - from).Abs();
        }

        /// <summary>Skryje obdélník výběru.</summary>
        public void HideBox() => box.Visible = false;

        /// <summary>Ukáže ducha budovy na ploše [x, z, šířka, hloubka] ve výšce <paramref name="ground"/> – zelený, nebo červený.</summary>
        public void ShowGhost(int x, int z, int width, int depth, bool valid, float ground)
        {
            ghost.Visible = true;
            ghost.Position = new Vector3(x + (width / 2f), ground + (GhostHeight / 2f), z + (depth / 2f));
            ghost.Scale = new Vector3(width, GhostHeight, depth);
            ghostMaterial.AlbedoColor = valid ? ValidGhost : InvalidGhost;
        }

        /// <summary>Skryje ducha budovy.</summary>
        public void HideGhost() => ghost.Visible = false;

        /// <summary>Nastaví řádek nápovědy (prázdný text = skrýt).</summary>
        public void SetHint(string text)
        {
            hint.Visible = text.Length > 0;
            hint.Text = text;
            Vector2 size = GetViewport().GetVisibleRect().Size;
            HudStyle.Place(hint, HudLayout.For(size.X, size.Y).Hint); // nad panelem výběru, ne přes něj
        }

        /// <summary>Skutečný obdélník nápovědy (kontrola HUD).</summary>
        public Rect2 HintRect => hint.GetGlobalRect();

        /// <summary>Stárnutí a kreslení značek.</summary>
        public override void _Process(double delta)
        {
            markerBatch.Clear();
            for (int i = markers.Count - 1; i >= 0; i--)
            {
                (Vector3 position, RgbColor color, float age) = markers[i];
                age += (float)delta;
                if (age >= MarkerLifetime)
                {
                    markers.RemoveAt(i);
                    continue;
                }

                markers[i] = (position, color, age);
                float size = MarkerSize * (1f - (age / MarkerLifetime));
                markerBatch.Add(position + new Vector3(0, MarkerHeight, 0), new Vector3(size, MarkerThickness, size), color);
            }

            markerBatch.Commit();
        }

        /// <summary>Barva značky: pohyb zelená, útok červená, těžba žlutá, stavba modrá, následování tyrkysová, bod shromáždění bílá.</summary>
        private static RgbColor ColorOf(OrderKind kind) => kind switch
        {
            OrderKind.Attack or OrderKind.AttackMove => new RgbColor(1f, 0.2f, 0.15f),
            OrderKind.Gather => new RgbColor(1f, 0.85f, 0.2f),
            OrderKind.Build => new RgbColor(0.3f, 0.6f, 1f),
            OrderKind.Follow => new RgbColor(0.2f, 0.95f, 0.95f),
            OrderKind.Rally => new RgbColor(1f, 1f, 1f),
            OrderKind.Ability => new RgbColor(0.75f, 0.4f, 1f),
            _ => new RgbColor(0.3f, 1f, 0.3f),
        };
    }
}
