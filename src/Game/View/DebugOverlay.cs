using System.Collections.Generic;
using Godot;
using Rts.Game.Logic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;

namespace Rts.Game.View
{
    /// <summary>
    /// Ladicí čáry ve 3D (přepínače v ladicím panelu F3): cesty jednotek, flow field,
    /// cílová místa a prostorová mřížka. Jen čte stav (přes <see cref="World.NavigationDebug"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Kreslí se přes <see cref="ImmediateMesh"/> – síť, která se každý snímek
    /// postaví znovu z čar. Na ladění ideální (jednoduché), pro hru by byla pomalá.
    /// </para>
    /// <para>
    /// Mřížka a flow field se kreslí jen v okně kolem bodu pohledu kamery
    /// (<see cref="WindowRadiusTiles"/>) – na mapě 512 × 512 by čar byly statisíce.
    /// I ladění respektuje mlhu: cesty a místa se kreslí jen u jednotek, které
    /// pohled vidí, a flow fieldy jen skupin týmu, jehož mlha se ukazuje.
    /// </para>
    /// </remarks>
    public partial class DebugOverlay : MeshInstance3D
    {
        /// <summary>Poloměr okna kolem bodu pohledu pro mřížku a flow field (dlaždice).</summary>
        private const int WindowRadiusTiles = 40;

        /// <summary>Výška čar nad terénem (nad vodou).</summary>
        private const float LineHeight = 0.12f;

        /// <summary>Délka šipky flow fieldu (zlomek cesty ke středu další dlaždice).</summary>
        private const float ArrowLength = 0.4f;

        /// <summary>Velikost křížku cílového místa.</summary>
        private const float SlotMarkSize = 0.3f;

        private static readonly Color PathColor = new Color(1f, 0.9f, 0.2f);
        private static readonly Color TargetColor = new Color(0.3f, 1f, 1f);
        private static readonly Color FlowColor = new Color(1f, 0.5f, 0.1f);
        private static readonly Color SlotColor = new Color(1f, 0.2f, 1f);
        private static readonly Color GridColor = new Color(1f, 1f, 1f, 0.35f);

        private readonly ImmediateMesh mesh = new ImmediateMesh();
        private readonly List<(Vector3 Point, Color Color)> vertices = new List<(Vector3, Color)>();
        private StandardMaterial3D material = null!;
        private TerrainHeights heights = null!;

        /// <summary>Kreslit cesty jednotek.</summary>
        public bool ShowPaths { get; set; }

        /// <summary>Kreslit flow fieldy skupin.</summary>
        public bool ShowFlowField { get; set; }

        /// <summary>Kreslit cílová místa.</summary>
        public bool ShowSlots { get; set; }

        /// <summary>Kreslit prostorovou mřížku odpuzování.</summary>
        public bool ShowSpatialGrid { get; set; }

        private bool AnyEnabled => ShowPaths || ShowFlowField || ShowSlots || ShowSpatialGrid;

        /// <summary>Připraví materiál (bez stínování, vždy navrchu).</summary>
        public override void _Ready()
        {
            material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                NoDepthTest = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            };
            Mesh = mesh;
            CastShadow = ShadowCastingSetting.Off;
        }

        /// <summary>Postaví čáry pro aktuální snímek.</summary>
        public void Redraw(GameSession session, Vector2 focus)
        {
            mesh.ClearSurfaces();
            if (!AnyEnabled)
            {
                return;
            }

            vertices.Clear();
            heights = session.Heights;
            World world = session.World;
            var center = new TileCoord((int)focus.X, (int)focus.Y);

            if (ShowSpatialGrid)
            {
                AddGrid(world.Map, center);
            }

            if (ShowFlowField)
            {
                AddFlowFields(world, session.Viewer, center);
            }

            if (ShowPaths || ShowSlots)
            {
                AddUnitLines(session);
            }

            if (vertices.Count == 0)
            {
                return;
            }

            mesh.SurfaceBegin(Mesh.PrimitiveType.Lines, material);
            foreach ((Vector3 point, Color color) in vertices)
            {
                mesh.SurfaceSetColor(color);
                mesh.SurfaceAddVertex(point);
            }

            mesh.SurfaceEnd();
        }

        private void AddUnitLines(GameSession session)
        {
            World world = session.World;
            float alpha = session.Clock.Alpha;
            foreach (Entity entity in world.Entities)
            {
                if (!session.Viewer.IsUnitVisible(world, entity) || !session.Interpolator.TryGet(entity.Id, alpha, out float x, out float z))
                {
                    continue;
                }

                Vector3 from = OnTerrain(x, z);
                if (ShowPaths && entity.HasMoveTarget)
                {
                    // Cesta A* (seznam dlaždic) od aktuálního bodu; jednotky na flow fieldu cestu
                    // nemají – u nich čára k cíli rozkazu.
                    Vector3 previous = from;
                    for (int i = entity.PathIndex; i < entity.Path.Count; i++)
                    {
                        Vector3 next = TileCenter(entity.Path[i]);
                        AddLine(previous, next, PathColor);
                        previous = next;
                    }

                    if (entity.PathIndex >= entity.Path.Count)
                    {
                        AddLine(from, ToVector(entity.MoveTarget), TargetColor);
                    }
                }

                if (ShowSlots && world.NavigationDebug.TryGetSlotPosition(entity, out FixVec2 slot))
                {
                    Vector3 s = ToVector(slot);
                    AddLine(s + new Vector3(-SlotMarkSize, 0, -SlotMarkSize), s + new Vector3(SlotMarkSize, 0, SlotMarkSize), SlotColor);
                    AddLine(s + new Vector3(-SlotMarkSize, 0, SlotMarkSize), s + new Vector3(SlotMarkSize, 0, -SlotMarkSize), SlotColor);
                    AddLine(from, s, SlotColor);
                }
            }
        }

        private void AddFlowFields(World world, ViewerPerspective viewer, TileCoord center)
        {
            foreach (MoveGroup group in world.MoveGroups)
            {
                if ((!viewer.ShowsEverything && group.Team != viewer.FogTeam)
                    || !world.NavigationDebug.TryGetFlowField(group.Id, out FlowField? field))
                {
                    continue;
                }

                for (int y = center.Y - WindowRadiusTiles; y <= center.Y + WindowRadiusTiles; y++)
                {
                    for (int x = center.X - WindowRadiusTiles; x <= center.X + WindowRadiusTiles; x++)
                    {
                        var tile = new TileCoord(x, y);
                        if (field.TryGetNextTile(tile, out TileCoord next))
                        {
                            Vector3 a = TileCenter(tile);
                            Vector3 b = a + ((TileCenter(next) - a) * ArrowLength);
                            AddLine(a, b, FlowColor);
                        }
                    }
                }
            }
        }

        private void AddGrid(Map map, TileCoord center)
        {
            int cell = NavigationDebugView.SpatialGridCellSizeTiles;
            int minX = System.Math.Max(0, (center.X - WindowRadiusTiles) / cell * cell);
            int maxX = System.Math.Min(map.Width, center.X + WindowRadiusTiles);
            int minY = System.Math.Max(0, (center.Y - WindowRadiusTiles) / cell * cell);
            int maxY = System.Math.Min(map.Height, center.Y + WindowRadiusTiles);
            for (int x = minX; x <= maxX; x += cell)
            {
                for (int y = minY; y < maxY; y += cell)
                {
                    AddLine(OnTerrain(x, y), OnTerrain(x, System.Math.Min(y + cell, maxY)), GridColor);
                }
            }

            for (int y = minY; y <= maxY; y += cell)
            {
                for (int x = minX; x < maxX; x += cell)
                {
                    AddLine(OnTerrain(x, y), OnTerrain(System.Math.Min(x + cell, maxX), y), GridColor);
                }
            }
        }

        private void AddLine(Vector3 a, Vector3 b, Color color)
        {
            vertices.Add((a, color));
            vertices.Add((b, color));
        }

        /// <summary>Bod těsně nad viditelným povrchem.</summary>
        private Vector3 OnTerrain(float x, float z) => new Vector3(x, heights.SurfaceAt(x, z) + LineHeight, z);

        private Vector3 TileCenter(TileCoord tile) => OnTerrain(tile.X + 0.5f, tile.Y + 0.5f);

        private Vector3 ToVector(FixVec2 point) => OnTerrain(PositionInterpolator.ToFloat(point.X), PositionInterpolator.ToFloat(point.Y));
    }
}
