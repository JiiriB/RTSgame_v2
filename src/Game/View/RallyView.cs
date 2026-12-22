using Godot;
using Rts.Game.Logic;
using Rts.Sim.GameWorld;

namespace Rts.Game.View
{
    /// <summary>
    /// Bod shromáždění vybrané vlastní budovy na mapě (úkol 6.4): tečkovaná čára od budovy,
    /// vlajka v místě bodu a u objektu prstenec kolem cíle. Barva podle druhu bodu
    /// (<see cref="RallyPointInfo.ColorOf"/>).
    /// </summary>
    /// <remarks>
    /// Čára je z teček, ne z jednoho protaženého tvaru: tečky se nemusí natáčet
    /// (<see cref="ShapeBatch"/> umí jen polohu a velikost) a na šikmém pohledu jsou
    /// čitelnější. Co ukázat, rozhoduje testovaná logika; uzel jen kreslí.
    /// </remarks>
    public partial class RallyView : Node3D
    {
        /// <summary>Rozestup a průměr teček čáry (dlaždice); na dlouhé čáře se rozestup zvětší.</summary>
        private const float DotSpacing = 0.8f;
        private const float DotSize = 0.22f;
        private const int MaxDots = 200;

        /// <summary>Výška, ve které leží tečky a prstenec (nad kroužky jednotek).</summary>
        private const float GroundHeight = 0.09f;

        /// <summary>Rozměry vlajky (dlaždice).</summary>
        private const float PoleHeight = 2f;
        private const float PoleWidth = 0.09f;
        private static readonly Vector3 FlagSize = new Vector3(0.8f, 0.5f, 0.06f);

        /// <summary>Průměr prstence jako násobek průměru cíle a jeho tloušťka.</summary>
        private const float RingScale = 1.9f;
        private const float RingThickness = 0.25f;

        private ShapeBatch dots = null!;
        private ShapeBatch boxes = null!;
        private ShapeBatch rings = null!;

        /// <summary>Právě kreslený bod, nebo null (kontrola HUD).</summary>
        public RallyPointInfo? Shown { get; private set; }

        /// <summary>Vytvoří dávky tvarů.</summary>
        public override void _Ready()
        {
            // Bez stínování: značka je součást ovládání, ne předmět ve světě.
            var material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                VertexColorIsSrgb = true,
            };
            dots = AddBatch(new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 12 }, material);
            boxes = AddBatch(new BoxMesh { Size = Vector3.One }, material);
            rings = AddBatch(new TorusMesh { InnerRadius = 0.42f, OuterRadius = 0.5f }, material);
        }

        /// <summary>Překreslí bod podle výběru (každý snímek – cíl se může hýbat).</summary>
        public void Redraw(GameSession session, Selection selection)
        {
            dots.Clear();
            boxes.Clear();
            rings.Clear();
            Shown = selection.Kind == SelectionKind.OwnBuilding ? RallyPointInfo.Of(session.World, session.Viewer, selection.Single) : null;
            if (Shown != null && session.World.TryGetBuilding(selection.Single, out Building? building))
            {
                Draw(session, building, Shown);
            }

            dots.Commit();
            boxes.Commit();
            rings.Commit();
        }

        private void Draw(GameSession session, Building building, RallyPointInfo info)
        {
            RgbColor color = RallyPointInfo.ColorOf(info.Kind);
            var point = new Vector3(PositionInterpolator.ToFloat(info.Point.X), 0, PositionInterpolator.ToFloat(info.Point.Y));
            if (info.VisibleUnit.IsValid && session.Interpolator.TryGet(info.VisibleUnit, session.Clock.Alpha, out float x, out float z))
            {
                // Viditelná jednotka: plynulá poloha, aby vlajka mezi kroky neposkakovala.
                point = new Vector3(x, 0, z);
            }

            var from = new Vector3(building.Origin.X + (building.Width / 2f), 0, building.Origin.Y + (building.Height / 2f));
            TerrainHeights heights = session.Heights;
            float length = from.DistanceTo(point);
            float spacing = Mathf.Max(DotSpacing, length / MaxDots);
            for (float at = spacing; at < length; at += spacing)
            {
                Vector3 dot = from.Lerp(point, at / length);
                bool underBuilding = dot.X > building.Origin.X && dot.X < building.Origin.X + building.Width
                    && dot.Z > building.Origin.Y && dot.Z < building.Origin.Y + building.Height;
                if (!underBuilding)
                {
                    dots.Add(dot + new Vector3(0, heights.SurfaceAt(dot.X, dot.Z) + GroundHeight, 0), new Vector3(DotSize, 0.03f, DotSize), color);
                }
            }

            point.Y = heights.SurfaceAt(point.X, point.Z);
            if (info.TargetRadius > 0)
            {
                (float slopeX, float slopeZ) = heights.SlopeAt(point.X, point.Z);
                float ring = 2f * info.TargetRadius * RingScale;
                rings.Add(point + new Vector3(0, GroundHeight, 0), new Vector3(ring, RingThickness, ring), color, slopeX, slopeZ);
            }

            // Vlajka stojí nad cílem (u budovy a ložiska vyčnívá nad jejich tvar).
            float baseHeight = info.TargetRadius;
            boxes.Add(point + new Vector3(0, baseHeight + (PoleHeight / 2f), 0), new Vector3(PoleWidth, PoleHeight, PoleWidth), color);
            boxes.Add(point + new Vector3(FlagSize.X / 2f, baseHeight + PoleHeight - (FlagSize.Y / 2f), 0), FlagSize, color);
        }

        private ShapeBatch AddBatch(Mesh mesh, Material material)
        {
            var batch = new ShapeBatch(mesh, material);
            batch.Node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            AddChild(batch.Node);
            return batch;
        }
    }
}
