using System;
using Godot;
using Rts.Game.Logic;

namespace Rts.Game.View
{
    /// <summary>
    /// Minimapa v levém dolním rohu (úkol 6.5): obraz mapy z textury, obrys pohledu
    /// kamery; levé tlačítko (i tažení) přesouvá kameru, pravé zadá příkaz do místa.
    /// V režimu útoku za pohybu (klávesa A) zadá levé tlačítko útok za pohybu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Dvě rychlosti obnovy: obraz (<see cref="MinimapImage"/>, práce úměrná velikosti
    /// mapy) se přepočítá jen několikrát za sekundu; obrys kamery jsou čtyři čáry
    /// a překreslí se hned, jak se kamera pohne – jinak by při posunu poskakoval.
    /// </para>
    /// <para>
    /// Uzel nic neposílá do simulace sám: kliknutí jen ohlásí bod mapy a příkaz
    /// vytvoří <see cref="PlayerInput"/> stejnou cestou jako klik do mapy.
    /// </para>
    /// </remarks>
    public partial class MinimapView : Panel
    {
        /// <summary>Jak často se přepočítá obraz (s) – 5× za sekundu.</summary>
        private const double RefreshSeconds = 0.2;

        /// <summary>Šířka rámečku kolem mapy (px).</summary>
        private const float FrameWidth = 3;

        /// <summary>Velikost značky jednotky a nejmenšího ložiska na obrazovce (px).</summary>
        private const float UnitMarkPixels = 3;
        private const float DepositMarkPixels = 2;

        /// <summary>Tloušťka obrysu pohledu kamery (px).</summary>
        private const float ViewLineWidth = 1.5f;

        private static readonly Color ViewLineColor = new Color(1f, 1f, 1f, 0.95f);

        private static readonly Color FrameColor = new Color(0.45f, 0.45f, 0.5f);

        private readonly Vector2[] viewOutline = new Vector2[5];
        private MinimapImage image = null!;
        private Image pixels = null!;
        private ImageTexture texture = null!;
        private Control mapArea = null!;
        private TextureRect picture = null!;
        private Control outline = null!;
        private double sinceRefresh = RefreshSeconds;
        private bool movingCamera;

        /// <summary>Relace, ze které minimapa čte.</summary>
        public GameSession Session { get; set; } = null!;

        /// <summary>Kamera – obrys pohledu a přesun kliknutím.</summary>
        public RtsCamera Camera { get; set; } = null!;

        /// <summary>Terén – zdroj mlhy (stejná jako na mapě).</summary>
        public TerrainView Terrain { get; set; } = null!;

        /// <summary>Zobrazení objektů – nakreslené budovy a ložiska.</summary>
        public EntityView Entities { get; set; } = null!;

        /// <summary>Pravé tlačítko: bod mapy (x, z) v dlaždicích.</summary>
        public event Action<Vector2>? CommandRequested;

        /// <summary>Je zapnutý režim útoku za pohybu? (Ptá se ovládání.)</summary>
        public Func<bool> IsAttackMoveMode { get; set; } = () => false;

        /// <summary>Levé tlačítko v režimu útoku za pohybu: bod mapy (x, z) v dlaždicích.</summary>
        public event Action<Vector2>? AttackMoveRequested;

        /// <summary>Vytvoří obraz a obrys.</summary>
        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Stop;
            StyleBoxFlat frame = HudStyle.PanelStyle(0.9f);
            frame.BorderColor = FrameColor; // jinak by minimapa na neprozkoumané (černé) ploše splynula
            frame.SetBorderWidthAll((int)FrameWidth);
            AddThemeStyleboxOverride("panel", frame);

            image = new MinimapImage(Session.Map, Session.Surfaces);
            pixels = Image.CreateFromData(image.Width, image.Height, false, Image.Format.Rgb8, image.Pixels);
            texture = ImageTexture.CreateFromImage(pixels);

            // Oříznutí: obrys pohledu u kraje mapy přečnívá a nesmí se kreslit mimo minimapu.
            mapArea = new Control { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
            AddChild(mapArea);
            picture = new TextureRect
            {
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            mapArea.AddChild(picture);
            picture.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            outline = new Control { MouseFilter = MouseFilterEnum.Ignore };
            outline.Draw += () => outline.DrawPolyline(viewOutline, ViewLineColor, ViewLineWidth, true);
            mapArea.AddChild(outline);
            outline.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

            Resized += PlaceMap;
            PlaceMap();
        }

        /// <summary>Několikrát za sekundu přepočítá obraz, každý snímek ověří obrys kamery.</summary>
        public override void _Process(double delta)
        {
            sinceRefresh += delta;
            if (sinceRefresh >= RefreshSeconds)
            {
                sinceRefresh = 0;
                RefreshImage();
            }

            UpdateOutline();

            // Nad ovládacím prvkem platí JEHO kurzor, ne výchozí – křížek režimu útoku
            // by jinak nad minimapou zmizel.
            MouseDefaultCursorShape = IsAttackMoveMode() ? CursorShape.Cross : CursorShape.Arrow;
        }

        /// <summary>
        /// Levé tlačítko a tažení = kamera (v režimu útoku za pohybu = cíl útoku),
        /// pravé = příkaz.
        /// </summary>
        /// <remarks>
        /// Godot posílá pohyb myši prvku, na kterém bylo tlačítko stisknuté, i když
        /// kurzor mezitím vyjede ven – tažení se proto nepřeruší na okraji minimapy.
        /// </remarks>
        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left } left)
            {
                bool attackMove = left.Pressed && IsAttackMoveMode();
                movingCamera = left.Pressed && !attackMove;
                if (attackMove)
                {
                    // Kamera zůstane, kde je – hráč jen posílá armádu.
                    AttackMoveRequested?.Invoke(MapPoint(left.Position));
                }
                else if (left.Pressed)
                {
                    Camera.SetFocus(MapPoint(left.Position));
                }

                AcceptEvent();
            }
            else if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } right)
            {
                CommandRequested?.Invoke(MapPoint(right.Position));
                AcceptEvent();
            }
            else if (@event is InputEventMouseMotion motion && movingCamera)
            {
                Camera.SetFocus(MapPoint(motion.Position));
                AcceptEvent();
            }
        }

        /// <summary>Bod mapy pod bodem minimapy (souřadnice tohoto uzlu).</summary>
        private Vector2 MapPoint(Vector2 local)
        {
            (float x, float z) = MinimapMath.ToMap(local.X, local.Y, MapRect(), image.Width, image.Height);
            return new Vector2(x, z);
        }

        /// <summary>Kde uvnitř uzlu leží obraz mapy.</summary>
        private HudRect MapRect() => new HudRect(mapArea.Position.X, mapArea.Position.Y, mapArea.Size.X, mapArea.Size.Y);

        /// <summary>Umístí obraz do rámečku se zachováním poměru stran mapy.</summary>
        private void PlaceMap()
        {
            HudRect fit = MinimapMath.FitMap(Size.X - (2 * FrameWidth), Size.Y - (2 * FrameWidth), image.Width, image.Height);
            mapArea.Position = new Vector2(fit.X + FrameWidth, fit.Y + FrameWidth);
            mapArea.Size = new Vector2(fit.Width, fit.Height);
            sinceRefresh = RefreshSeconds; // jiná velikost = jiná velikost značek
        }

        /// <summary>Přepočítá obraz a pošle ho na GPU (jinak se volá sám podle <see cref="RefreshSeconds"/>).</summary>
        public void RefreshImage()
        {
            HudRect rect = MapRect();
            image.Render(
                Session.World,
                Session.Viewer,
                Terrain.FogBytes,
                Entities.ShownStatic,
                MinimapMath.MarkTiles(UnitMarkPixels, rect, image.Width),
                MinimapMath.MarkTiles(DepositMarkPixels, rect, image.Width));
            pixels.SetData(image.Width, image.Height, false, Image.Format.Rgb8, image.Pixels);
            texture.Update(pixels);
        }

        /// <summary>
        /// Obrys pohledu: rohy obrazovky promítnuté na zem. Kamera je skloněná, takže
        /// vzniká lichoběžník (nahoře je vidět dál, a tedy širší kus mapy).
        /// </summary>
        private void UpdateOutline()
        {
            Vector2 screen = GetViewportRect().Size;
            var corners = new[] { Vector2.Zero, new Vector2(screen.X, 0), screen, new Vector2(0, screen.Y) };
            var local = new HudRect(0, 0, mapArea.Size.X, mapArea.Size.Y);
            bool changed = false;
            for (int i = 0; i < viewOutline.Length; i++)
            {
                if (!Camera.TryGroundUnderMouse(corners[i % corners.Length], out Vector3 ground))
                {
                    return;
                }

                (float x, float y) = MinimapMath.ToPixel(ground.X, ground.Z, local, image.Width, image.Height);
                var point = new Vector2(x, y);
                changed |= !point.IsEqualApprox(viewOutline[i]);
                viewOutline[i] = point;
            }

            if (changed)
            {
                outline.QueueRedraw();
            }
        }
    }
}
