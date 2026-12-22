using System.Collections.Generic;
using Godot;
using Rts.Game.Logic;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.View
{
    /// <summary>
    /// Kreslí jednotky (barevné tvary podle rasy a typu z <c>visual</c> v datech),
    /// budovy (kvádry) a ložiska – vše přes <see cref="ShapeBatch"/> (MultiMesh).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Jednotky se kreslí KAŽDÝ SNÍMEK (interpolovaná poloha mezi kroky). Budovy
    /// a ložiska se mezi kroky nemění, takže se přestaví jen po kroku simulace
    /// (<see cref="RebuildStatic"/>).
    /// </para>
    /// <para>
    /// Barva těla = barva typu z dat (rasa a role), barva hráče = kroužek pod
    /// jednotkou a podstava budovy (<see cref="PlayerPalette"/>).
    /// </para>
    /// </remarks>
    public partial class EntityView : Node3D
    {
        /// <summary>Výška těla jednotky jako násobek jejího průměru.</summary>
        private const float UnitHeightPerDiameter = 1.7f;

        /// <summary>Průměr kroužku hráče jako násobek průměru jednotky.</summary>
        private const float RingScale = 1.35f;

        /// <summary>Tloušťka kroužku / podstavy.</summary>
        private const float PlateThickness = 0.06f;

        /// <summary>Hotová budova: výška = základ + tolik × kratší strana.</summary>
        private const float BuildingBaseHeight = 0.8f;
        private const float BuildingHeightPerTile = 0.35f;

        /// <summary>Výška základů (ještě neblokují, plochá deska).</summary>
        private const float FoundationHeight = 0.08f;

        /// <summary>Výška rozestavěné budovy na začátku stavby (zlomek plné výšky).</summary>
        private const float ConstructionStartFraction = 0.15f;

        /// <summary>Okraj mezi budovou a hranou jejích dlaždic (aby šly rozlišit sousední budovy).</summary>
        private const float BuildingInset = 0.08f;

        /// <summary>Převod bajtu mlhy (0–255) na jas 0–1; objekty v mlze se ztmaví stejně jako terén.</summary>
        private const float ByteToUnit = 1f / 255f;

        /// <summary>Zástupné rozměry ložisek 1 × 1: šířka stromu (válec) a ostatních tvarů.</summary>
        private const float SmallTreeFootprint = 0.45f;
        private const float SmallDepositFootprint = 0.75f;

        /// <summary>Zástupné výšky ložisek 1 × 1: strom (válec), keř / perly (koule), ostatní (kvádr).</summary>
        private const float SmallTreeHeight = 1.5f;
        private const float SmallSphereHeight = 0.75f;
        private const float SmallBoxHeight = 0.6f;

        /// <summary>Výška velkého ložiska (důl, lom) a okraj mezi ním a hranou dlaždic.</summary>
        private const float LargeDepositHeight = 0.9f;
        private const float LargeDepositInset = 0.15f;

        /// <summary>Vyčerpané trvalé ložisko: zlomek výšky a jasu.</summary>
        private const float DepletedScale = 0.4f;

        /// <summary>Ztmavení základů a rozestavěné budovy (hotová budova má plnou barvu).</summary>
        private const float FoundationShade = 0.6f;
        private const float ConstructionShade = 0.75f;

        /// <summary>Výchozí barva typu bez <c>visual.color</c>.</summary>
        private static readonly RgbColor DefaultColor = new RgbColor(0.8f, 0.8f, 0.8f);

        private readonly Dictionary<string, ShapeBatch> unitShapes = new Dictionary<string, ShapeBatch>();
        private readonly Dictionary<string, ShapeBatch> staticShapes = new Dictionary<string, ShapeBatch>();
        private readonly List<StaticObjectInfo> staticObjects = new List<StaticObjectInfo>();
        private readonly List<StaticObjectInfo> shownStatic = new List<StaticObjectInfo>();
        private ShapeBatch rings = null!;
        private ShapeBatch plates = null!;
        private ShapeBatch highlights = null!;
        private TerrainHeights heights = null!;

        /// <summary>Barva zvýraznění vybraných vlastních objektů.</summary>
        private static readonly RgbColor OwnSelectionColor = new RgbColor(0.35f, 1f, 0.35f);

        /// <summary>Barva zvýraznění vybraného cizího objektu (jen prohlížení).</summary>
        private static readonly RgbColor ForeignSelectionColor = new RgbColor(1f, 0.85f, 0.2f);

        /// <summary>Kroužek výběru: průměr jako násobek průměru jednotky (vykoukne zpod kroužku hráče).</summary>
        private const float SelectionRingScale = 1.75f;

        /// <summary>Tloušťka kroužku výběru (tenčí než kroužek hráče, aby ho nepřekryl).</summary>
        private const float SelectionRingThickness = 0.03f;

        /// <summary>Okraj zvýraznění vybrané budovy kolem jejích dlaždic.</summary>
        private const float SelectionPlateMargin = 0.25f;

        /// <summary>Počet jednotek nakreslených v posledním snímku (ladicí panel).</summary>
        public int DrawnUnits { get; private set; }

        /// <summary>
        /// Budovy a ložiska, které jsou právě nakreslené (po posledním <see cref="RebuildStatic"/>).
        /// Ovládání z nich vybírá – co se nekreslí, nejde ani kliknout.
        /// </summary>
        public IReadOnlyList<StaticObjectInfo> ShownStatic => shownStatic;

        /// <summary>Vytvoří dávky pro všechny zástupné tvary (Volá se jednou).</summary>
        public void Build(TerrainHeights terrainHeights)
        {
            heights = terrainHeights;
            // Barvy z dat jsou v sRGB („#RRGGBB“ jak je vidí člověk), shader počítá lineárně –
            // VertexColorIsSrgb je převede. Bez toho by byly všechny barvy vybledlé.
            var material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.8f };
            foreach (string shape in VisualDef.AllowedShapes)
            {
                unitShapes[shape] = AddBatch(CreateMesh(shape), material);
                staticShapes[shape] = AddBatch(CreateMesh(shape), material);
            }

            rings = AddBatch(CreateMesh("cylinder"), material);
            plates = AddBatch(CreateMesh("box"), material);
            highlights = AddBatch(CreateMesh("cylinder"), material);
        }

        /// <summary>Nakreslí jednotky v interpolované poloze a zvýraznění výběru (každý snímek).</summary>
        public void UpdateUnits(GameSession session, Selection selection)
        {
            highlights.Clear();
            foreach (ShapeBatch batch in unitShapes.Values)
            {
                batch.Clear();
            }

            rings.Clear();
            World world = session.World;
            float alpha = session.Clock.Alpha;
            int drawn = 0;
            foreach (Entity entity in world.Entities)
            {
                if (!session.Viewer.IsUnitVisible(world, entity)
                    || !session.Interpolator.TryGet(entity.Id, alpha, out float x, out float z))
                {
                    continue;
                }

                VisualDef? visual = entity.UnitType?.Visual;
                float diameter = 2f * PositionInterpolator.ToFloat(entity.CollisionRadius);
                float bodyHeight = diameter * UnitHeightPerDiameter;
                float ground = heights.UnitBase(entity.MovementIndex, x, z);
                ShapeBatch body = Batch(unitShapes, visual?.Shape, "capsule");
                body.Add(new Vector3(x, ground + (bodyHeight / 2f), z), new Vector3(diameter, bodyHeight, diameter), RgbColor.FromHex(visual?.Color, DefaultColor));

                float ring = diameter * RingScale;

                // Kroužky leží na povrchu (u letce pod ním) a naklánějí se podle svahu.
                float plateY = heights.ModeOf(entity.MovementIndex) == UnitGroundMode.Fly ? heights.SurfaceAt(x, z) : ground;
                (float slopeX, float slopeZ) = heights.SlopeAt(x, z);
                rings.Add(new Vector3(x, plateY + (PlateThickness / 2f), z), new Vector3(ring, PlateThickness, ring), PlayerPalette.Get(entity.OwnerId), slopeX, slopeZ);
                if (selection.Contains(entity.Id))
                {
                    float selected = diameter * SelectionRingScale;
                    RgbColor color = selection.Kind == SelectionKind.OwnUnits ? OwnSelectionColor : ForeignSelectionColor;
                    highlights.Add(new Vector3(x, plateY + (SelectionRingThickness / 2f), z), new Vector3(selected, SelectionRingThickness, selected), color, slopeX, slopeZ);
                }

                drawn++;
            }

            foreach (ShapeBatch batch in unitShapes.Values)
            {
                batch.Commit();
            }

            rings.Commit();
            AddBuildingHighlight(selection);
            highlights.Commit();
            DrawnUnits = drawn;
        }

        /// <summary>
        /// Přestaví budovy a ložiska z pohledu týmu (po kroku simulace nebo změně pohledu).
        /// Objekty v mlze ztmaví podle mlhy na jejich středu.
        /// </summary>
        public void RebuildStatic(GameSession session, byte[] fog)
        {
            foreach (ShapeBatch batch in staticShapes.Values)
            {
                batch.Clear();
            }

            plates.Clear();
            shownStatic.Clear();
            StaticObjectCollector.Collect(session.World, session.Viewer, staticObjects);
            int mapWidth = session.Map.Width;
            foreach (StaticObjectInfo info in staticObjects)
            {
                if (!StaticObjectCollector.IsShown(info, fog, mapWidth))
                {
                    continue; // neprozkoumané místo: černá plocha bez objektů
                }

                shownStatic.Add(info);

                TileCoord center = info.CenterTile;
                float light = fog.Length > 0 ? fog[(center.Y * mapWidth) + center.X] * ByteToUnit : 1f;

                if (info.Kind == KnownObjectKind.Building)
                {
                    AddBuilding(info, light);
                }
                else
                {
                    AddDeposit(info, light);
                }
            }

            foreach (ShapeBatch batch in staticShapes.Values)
            {
                batch.Commit();
            }

            plates.Commit();
        }

        /// <summary>Vybraná budova: plochý ovál pod ní v barvě výběru.</summary>
        private void AddBuildingHighlight(Selection selection)
        {
            if (!selection.Single.IsValid)
            {
                return;
            }

            foreach (StaticObjectInfo info in shownStatic)
            {
                if (info.Id == selection.Single)
                {
                    RgbColor color = selection.Kind == SelectionKind.OwnBuilding ? OwnSelectionColor : ForeignSelectionColor;
                    float hx = info.Origin.X + (info.Width / 2f);
                    float hz = info.Origin.Y + (info.Height / 2f);
                    (float slopeX, float slopeZ) = heights.SlopeAt(hx, hz);
                    highlights.Add(
                        new Vector3(hx, heights.Footprint(info.Origin.X, info.Origin.Y, info.Width, info.Height).Average + (SelectionRingThickness / 2f), hz),
                        new Vector3(info.Width + (2 * SelectionPlateMargin), SelectionRingThickness, info.Height + (2 * SelectionPlateMargin)),
                        color,
                        slopeX,
                        slopeZ);
                    return;
                }
            }
        }

        private void AddBuilding(StaticObjectInfo info, float light)
        {
            float w = info.Width;
            float d = info.Height;
            float fullHeight = BuildingBaseHeight + (BuildingHeightPerTile * Mathf.Min(w, d));
            RgbColor color = RgbColor.FromHex(info.Visual.Color, DefaultColor);
            float bodyHeight;
            switch (info.State)
            {
                case BuildingState.Foundation:
                    bodyHeight = FoundationHeight;
                    color = color.Scale(FoundationShade);
                    break;
                case BuildingState.UnderConstruction:
                    bodyHeight = fullHeight * Mathf.Lerp(ConstructionStartFraction, 1f, info.ProgressPercent / 100f);
                    color = color.Scale(ConstructionShade);
                    break;
                default:
                    bodyHeight = fullHeight;
                    break;
            }

            float cx = info.Origin.X + (w / 2f);
            float cz = info.Origin.Y + (d / 2f);


            // Stojí na průměrné výšce plochy; podstava i stěny sahají k nejnižšímu bodu svahu.
            (float ground, float lowest) = heights.Footprint(info.Origin.X, info.Origin.Y, info.Width, info.Height);
            float plate = ground - lowest + PlateThickness;
            plates.Add(new Vector3(cx, lowest + (plate / 2f), cz), new Vector3(w, plate, d), PlayerPalette.Get(info.OwnerId).Scale(light));
            Batch(staticShapes, info.Visual.Shape, "box").Add(
                new Vector3(cx, ground + PlateThickness + (bodyHeight / 2f), cz),
                new Vector3(w - (2 * BuildingInset), bodyHeight, d - (2 * BuildingInset)),
                color.Scale(light));
        }

        private void AddDeposit(StaticObjectInfo info, float light)
        {
            float w = info.Width;
            float d = info.Height;
            string shape = info.Visual.Shape.Length > 0 ? info.Visual.Shape : "box";
            bool small = info.Width == 1 && info.Height == 1;

            // Zástupné rozměry podle tvaru: strom (válec) vysoký a úzký, keř (koule) kulatý, doly nízké.
            float footprint = shape == "cylinder" ? SmallTreeFootprint : SmallDepositFootprint;
            float bodyHeight = !small ? LargeDepositHeight
                : shape == "cylinder" ? SmallTreeHeight
                : shape == "sphere" ? SmallSphereHeight
                : SmallBoxHeight;
            RgbColor color = RgbColor.FromHex(info.Visual.Color, DefaultColor);
            if (info.Depleted)
            {
                // Vyčerpané trvalé ložisko (3 × 3) dál blokuje – nízké a šedivé.
                bodyHeight *= DepletedScale;
                color = color.Scale(DepletedScale);
            }

            float cx = info.Origin.X + (w / 2f);
            float cz = info.Origin.Y + (d / 2f);
            Vector3 size = small
                ? new Vector3(footprint, bodyHeight, footprint)
                : new Vector3(w - (2 * LargeDepositInset), bodyHeight, d - (2 * LargeDepositInset));

            // Co by celé zmizelo pod vodou (ryby v hluboké vodě), plave na hladině.
            float ground = small ? heights.HeightAt(cx, cz) : heights.Footprint(info.Origin.X, info.Origin.Y, info.Width, info.Height).Average;
            float surface = heights.SurfaceAt(cx, cz);
            if (ground + bodyHeight <= surface)
            {
                ground = surface - (bodyHeight / 2f);
            }

            Batch(staticShapes, shape, "box").Add(new Vector3(cx, ground + (bodyHeight / 2f), cz), size, color.Scale(light));
        }

        private ShapeBatch AddBatch(Mesh mesh, Material material)
        {
            var batch = new ShapeBatch(mesh, material);
            AddChild(batch.Node);
            return batch;
        }

        private static ShapeBatch Batch(Dictionary<string, ShapeBatch> batches, string? shape, string fallback)
            => shape != null && batches.TryGetValue(shape, out ShapeBatch? batch) ? batch : batches[fallback];

        /// <summary>Tvar o rozměru 1 × 1 × 1 se středem v počátku (dávka ho natáhne).</summary>
        private static Mesh CreateMesh(string shape) => shape switch
        {
            "capsule" => new CapsuleMesh { Radius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 4 },
            "cylinder" => new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 12 },
            "sphere" => new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 6 },
            _ => new BoxMesh { Size = Vector3.One },
        };
    }
}
