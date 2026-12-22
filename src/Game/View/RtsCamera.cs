using Godot;
using Rts.Game.Logic;

namespace Rts.Game.View
{
    /// <summary>
    /// RTS kamera (úkol 6.1): šikmý pohled 55° bez otáčení, zoom kolečkem v mezích,
    /// posun šipkami, myší u okraje obrazovky a tažením prostředním tlačítkem.
    /// Kamera nesmí opustit mapu. (WASD kameru neposouvá – rozhodnuto 12/2026,
    /// klávesy jsou volné pro příkazy, A = útok za pohybu.)
    /// </summary>
    /// <remarks>
    /// <para>
    /// Kamera je čistě LOKÁLNÍ prezentace – není ve stavu simulace, v hashi,
    /// v uložené hře ani v replayi; každý hráč má svou a ostatní ji nevidí.
    /// Proto smí používat <c>float</c> a reálný čas snímku.
    /// </para>
    /// <para>
    /// Stav kamery = bod pohledu na zemi (<see cref="Focus"/>) a výška. Poloha a natočení
    /// <see cref="Camera3D"/> se z nich odvodí (<see cref="CameraMath.BackOffset"/>).
    /// Výpočty jsou v <see cref="CameraMath"/>, aby šly testovat bez Godotu.
    /// </para>
    /// </remarks>
    public partial class RtsCamera : Node3D
    {
        private CameraSettings settings = new CameraSettings();
        private Camera3D camera = null!;
        /// <summary>Nejmenší svislý odstup kamery od terénu pod ní (dlaždice).</summary>
        private const float TerrainClearance = 4f;

        private TerrainHeights heights = null!;
        private int mapWidth = 1;
        private int mapHeight = 1;
        private float height;
        private float targetHeight;

        // Tažení prostředním tlačítkem („uchop a táhni“): bod na zemi pod myší
        // při stisku musí zůstat pod myší.
        private bool dragging;
        private Vector3 dragAnchor;

        /// <summary>Bod pohledu na zemi (x, z) v dlaždicích – místo uprostřed obrazovky.</summary>
        public Vector2 Focus { get; private set; }

        /// <summary>Aktuální výška kamery.</summary>
        public float Height => height;

        /// <summary>Kamera Godotu (pro paprsky myši a ladicí panel).</summary>
        public Camera3D Camera => camera;

        /// <summary>
        /// Připraví kameru pro mapu a postaví ji nad bod <paramref name="start"/>
        /// (start místního hráče – „na začátku zápasu je kamera nad startem hráče“).
        /// </summary>
        public void Setup(CameraSettings cameraSettings, int width, int heightTiles, TerrainHeights terrainHeights, Vector2 start)
        {
            heights = terrainHeights;
            settings = cameraSettings;
            mapWidth = width;
            mapHeight = heightTiles;
            height = targetHeight = Mathf.Clamp(settings.StartHeight, settings.MinHeight, settings.MaxHeight);
            camera = new Camera3D { Current = true, Far = 2000f, Fov = 50f };
            AddChild(camera);
            SetFocus(start);
        }

        /// <summary>Přesune bod pohledu (oříznutý na mapu) a hned přepočítá polohu kamery.</summary>
        public void SetFocus(Vector2 focus)
        {
            (float x, float z) = CameraMath.ClampFocus(focus.X, focus.Y, mapWidth, mapHeight);
            Focus = new Vector2(x, z);
            ApplyTransform();
        }

        /// <summary>Zoom kolečkem a tažení prostředním tlačítkem.</summary>
        public override void _UnhandledInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton button)
            {
                if (button.Pressed && button.ButtonIndex == MouseButton.WheelUp)
                {
                    targetHeight = CameraMath.Zoom(targetHeight, 1, settings);
                }
                else if (button.Pressed && button.ButtonIndex == MouseButton.WheelDown)
                {
                    targetHeight = CameraMath.Zoom(targetHeight, -1, settings);
                }
                else if (button.ButtonIndex == MouseButton.Middle)
                {
                    dragging = button.Pressed && TryGroundUnderMouse(button.Position, out dragAnchor);
                }
            }
            else if (@event is InputEventMouseMotion motion && dragging
                && TryPlaneUnderMouse(motion.Position, dragAnchor.Y, out Vector3 current))
            {
                // Posuň kameru tak, aby se uchopený bod vrátil pod myš.
                Vector3 delta = dragAnchor - current;
                SetFocus(Focus + new Vector2(delta.X, delta.Z));
            }
        }

        /// <summary>Posun šipkami a u okraje, plynulý zoom.</summary>
        public override void _Process(double delta)
        {
            float dt = (float)delta;

            // Puštění nad HUD (minimapa, panel) spolkne ovládací prvek – tažení by „viselo“.
            dragging &= Input.IsMouseButtonPressed(MouseButton.Middle);
            Vector2 direction = Input.GetVector(InputActions.CameraLeft, InputActions.CameraRight, InputActions.CameraUp, InputActions.CameraDown);

            if (settings.EdgeScrollEnabled && !dragging && DisplayServer.WindowIsFocused())
            {
                Vector2 mouse = GetViewport().GetMousePosition();
                Vector2 size = GetViewport().GetVisibleRect().Size;
                (int ex, int ez) = CameraMath.EdgeScrollDirection(mouse.X, mouse.Y, size.X, size.Y, settings.EdgeMarginPixels);
                direction += new Vector2(ex, ez);
            }

            if (direction.LengthSquared() > 1f)
            {
                direction = direction.Normalized();
            }

            height = CameraMath.Smooth(height, targetHeight, settings.ZoomSmoothing, dt);
            SetFocus(Focus + (direction * CameraMath.PanSpeed(height, settings) * dt));
        }

        /// <summary>Průsečík paprsku z kamery přes bod obrazovky s terénem nebo hladinou (včetně výšky).</summary>
        public bool TryGroundUnderMouse(Vector2 screenPosition, out Vector3 point)
        {
            point = Vector3.Zero;
            if (camera == null)
            {
                return false;
            }

            Vector3 origin = camera.ProjectRayOrigin(screenPosition);
            Vector3 normal = camera.ProjectRayNormal(screenPosition);
            if (!heights.TryRaycast(origin.X, origin.Y, origin.Z, normal.X, normal.Y, normal.Z, out float x, out float y, out float z))
            {
                return false;
            }

            point = new Vector3(x, y, z);
            return true;
        }

        /// <summary>
        /// Průsečík s vodorovnou rovinou ve výšce uchopeného bodu – pro tažení kamery.
        /// S terénem by bod pod myší při přejezdu hrany útesu skočil a kamera by sebou škubla.
        /// </summary>
        private bool TryPlaneUnderMouse(Vector2 screenPosition, float planeY, out Vector3 point)
        {
            Vector3 origin = camera.ProjectRayOrigin(screenPosition);
            Vector3 normal = camera.ProjectRayNormal(screenPosition);
            bool hit = CameraMath.IntersectGround(origin.X, origin.Y, origin.Z, normal.X, normal.Y, normal.Z, out float x, out float z, planeY);
            point = new Vector3(x, planeY, z);
            return hit;
        }

        /// <summary>Poloha a natočení kamery z bodu pohledu, výšky a sklonu.</summary>
        private void ApplyTransform()
        {
            if (camera == null)
            {
                return;
            }

            float back = CameraMath.BackOffset(height, settings.PitchDegrees);
            float z = Focus.Y + back;
            float y = CameraMath.CameraY(height, heights.HillAt(Focus.X, Focus.Y), heights.SurfaceAt(Focus.X, z), TerrainClearance);
            camera.Position = new Vector3(Focus.X, y, z);

            // Sklon dolů kolem osy X; bez otáčení kolem svislé osy (díváme se na sever, −Z).
            camera.RotationDegrees = new Vector3(-settings.PitchDegrees, 0, 0);
        }
    }
}
