using System;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Výška terénu pro prezentaci (úkol 6.5a): kopce z mapy, dno vody a skály podle herní
    /// vrstvy, výška v libovolném bodě, průsečík paprsku a místo, kde stojí objekty.
    /// </summary>
    /// <remarks>
    /// <para>
    /// JEN VZHLED: simulace o výšce neví. Třída čte statickou mapu a nic do ní nepíše.
    /// </para>
    /// <para>
    /// Výšky jsou v mřížce s krokem ½ dlaždice (rohy, středy hran a STŘEDY dlaždic).
    /// Jen s rohy by jednodlaždicový rybník neměl kde klesnout – všechny jeho rohy sdílí
    /// souš. Se středem má i on dno v plné hloubce a souš kolem zůstane rovná a suchá.
    /// </para>
    /// <para>
    /// Uvnitř buňky se interpoluje po TROJÚHELNÍCÍCH se stejnou úhlopříčkou jako síť
    /// v <c>TerrainView</c>. Bilineární výpočet by se od nakreslené sítě mírně lišil
    /// a jednotky by se na svazích vznášely nebo bořily.
    /// </para>
    /// </remarks>
    public sealed class TerrainHeights
    {
        /// <summary>Kolik bodů mřížky připadá na dlaždici.</summary>
        public const int PointsPerTile = 2;

        /// <summary>Krok hledání průsečíku podél paprsku (vodorovně, dlaždice) a počet půlení.</summary>
        private const float RayStep = 0.2f;
        private const int RayBisections = 12;

        /// <summary>Největší počet kroků paprsku (téměř vodorovný paprsek).</summary>
        private const int MaxRaySteps = 4000;

        /// <summary>Vzdálenost bodů, ze kterých se počítá sklon, a jeho strop (kroužky na útesu).</summary>
        private const float SlopeSample = 0.25f;
        private const float MaxSlope = 1f;

        /// <summary>Kolem 0 = plochá souš; o tolik smí být bod paprsku nad povrchem mapy.</summary>
        private const float Margin = 0.01f;

        /// <summary>
        /// Rozteč bodů šumu skal (dlaždice): velké vlny dělají hřbety, malé drobné hrboly.
        /// Podíl malých vln je nízký, aby povrch zůstal hladký.
        /// </summary>
        private const float RockWave = 5f;
        private const float RockDetailWave = 2.5f;
        private const float RockDetailShare = 0.25f;

        private readonly float wadeHeight;
        private readonly int width;
        private readonly int height;
        private readonly int columns;
        private readonly int rows;
        private readonly float[] points;
        private readonly TerrainLook[] looks;
        private readonly MapHeightLayer hills;
        private readonly UnitGroundMode[] unitModes;

        /// <summary>Spočítá mřížku výšek. VÝKON: závisí na velikosti mapy – jednou při načtení.</summary>
        public TerrainHeights(Map map, MapHeightLayer hills, TerrainLookData data)
        {
            if (hills.Width != map.Width || hills.Height != map.Height)
            {
                throw new ArgumentException("Výšková mřížka nemá rozměry mapy.", nameof(hills));
            }

            this.hills = hills;
            width = map.Width;
            height = map.Height;
            columns = (width * PointsPerTile) + 1;
            rows = (height * PointsPerTile) + 1;
            WaterLevel = PositionInterpolator.ToFloat(data.WaterLevel);
            FlyHeight = PositionInterpolator.ToFloat(data.FlyHeight);
            wadeHeight = -PositionInterpolator.ToFloat(data.ShallowDepth);

            var byTerrain = new TerrainLook[map.Movement.TerrainTypes.Count];
            for (int i = 0; i < byTerrain.Length; i++)
            {
                byTerrain[i] = TerrainLooks.FromTerrainId(map.Movement.TerrainTypes[i].Id);
            }

            looks = new TerrainLook[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    looks[(y * width) + x] = byTerrain[map.GetTerrain(x, y)];
                }
            }

            unitModes = ClassifyMovement(map.Movement, byTerrain);
            points = new float[columns * rows];
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    float value = ComputePoint(column, row, data);
                    points[(row * columns) + column] = value;
                    MinHeight = MathF.Min(MinHeight, value);
                    MaxHeight = MathF.Max(MaxHeight, value);
                }
            }
        }

        /// <summary>Počet sloupců mřížky (2 × šířka + 1) – šířka výškové textury.</summary>
        public int Columns => columns;

        /// <summary>Počet řad mřížky (2 × výška + 1).</summary>
        public int Rows => rows;

        /// <summary>Výšky po řádcích (m) – data výškové textury.</summary>
        public ReadOnlySpan<float> Points => points;

        /// <summary>Výška hladiny vody.</summary>
        public float WaterLevel { get; }

        /// <summary>Výška letu nad terénem.</summary>
        public float FlyHeight { get; }

        /// <summary>Nejnižší bod terénu (nejvýš 0).</summary>
        public float MinHeight { get; }

        /// <summary>Nejvyšší bod terénu (nejméně 0).</summary>
        public float MaxHeight { get; }

        /// <summary>Výška terénu (u vody dno) v bodě; mimo mapu výška nejbližšího okraje.</summary>
        public float HeightAt(float x, float z)
        {
            float gx = Math.Clamp(x * PointsPerTile, 0f, columns - 1);
            float gz = Math.Clamp(z * PointsPerTile, 0f, rows - 1);
            int column = Math.Min((int)gx, columns - 2);
            int row = Math.Min((int)gz, rows - 2);
            float fx = gx - column;
            float fz = gz - row;
            int i = (row * columns) + column;
            float a = points[i];
            float b = points[i + 1];
            float c = points[i + columns];
            float d = points[i + columns + 1];

            // Úhlopříčka vede z pravého horního (b) do levého dolního (c) bodu buňky.
            return fx + fz <= 1f
                ? a + ((b - a) * fx) + ((c - a) * fz)
                : d + ((c - d) * (1f - fx)) + ((b - d) * (1f - fz));
        }

        /// <summary>Výška viditelného povrchu: hladina na vodní dlaždici, jinak terén.</summary>
        public float SurfaceAt(float x, float z)
        {
            float ground = HeightAt(x, z);
            return IsWater(x, z) ? MathF.Max(ground, WaterLevel) : ground;
        }

        /// <summary>
        /// Výška samotných kopců z mapy (bez skal a vody), plynulá – podle ní se zvedá kamera.
        /// Se skalami by při přejíždění útesu poskočila.
        /// </summary>
        public float HillAt(float x, float z)
        {
            float cx = Math.Clamp(x, 0f, width);
            float cz = Math.Clamp(z, 0f, height);
            int tx = Math.Min((int)cx, width - 1);
            int tz = Math.Min((int)cz, height - 1);
            float fx = cx - tx;
            float fz = cz - tz;
            float top = Corner(tx, tz) + ((Corner(tx + 1, tz) - Corner(tx, tz)) * fx);
            float bottom = Corner(tx, tz + 1) + ((Corner(tx + 1, tz + 1) - Corner(tx, tz + 1)) * fx);
            return top + ((bottom - top) * fz);
        }

        /// <summary>Sklon viditelného povrchu (změna výšky na dlaždici) – naklonění kroužků.</summary>
        public (float X, float Z) SlopeAt(float x, float z)
        {
            float dx = (SurfaceAt(x + SlopeSample, z) - SurfaceAt(x - SlopeSample, z)) / (2f * SlopeSample);
            float dz = (SurfaceAt(x, z + SlopeSample) - SurfaceAt(x, z - SlopeSample)) / (2f * SlopeSample);
            return (Math.Clamp(dx, -MaxSlope, MaxSlope), Math.Clamp(dz, -MaxSlope, MaxSlope));
        }

        /// <summary>Jak se jednotka s tímto způsobem pohybu drží terénu.</summary>
        public UnitGroundMode ModeOf(int movementIndex)
            => (uint)movementIndex < (uint)unitModes.Length ? unitModes[movementIndex] : UnitGroundMode.Walk;

        /// <summary>
        /// Výška, ve které jednotka stojí: chodec na dně (v mělčině se brodí), hybrid se
        /// brodí i v hluboké vodě (nejníž na dně mělčiny), loď na hladině, letec v pevné výšce nad povrchem.
        /// </summary>
        public float UnitBase(int movementIndex, float x, float z) => ModeOf(movementIndex) switch
        {
            UnitGroundMode.Fly => SurfaceAt(x, z) + FlyHeight,
            UnitGroundMode.Float => SurfaceAt(x, z),
            UnitGroundMode.Wade => MathF.Max(HeightAt(x, z), wadeHeight),
            _ => HeightAt(x, z),
        };

        /// <summary>
        /// Průměrná a nejnižší výška plochy objektu. Budova stojí na průměru a její stěny
        /// sahají až k nejnižšímu bodu, aby na svahu pod ní nebyla mezera.
        /// </summary>
        public (float Average, float Lowest) Footprint(int x, int y, int tilesWide, int tilesDeep)
        {
            float sum = 0;
            int count = 0;
            float lowest = float.MaxValue;
            int lastColumn = Math.Min((x + tilesWide) * PointsPerTile, columns - 1);
            int lastRow = Math.Min((y + tilesDeep) * PointsPerTile, rows - 1);
            for (int row = Math.Max(0, y * PointsPerTile); row <= lastRow; row++)
            {
                for (int column = Math.Max(0, x * PointsPerTile); column <= lastColumn; column++)
                {
                    float value = points[(row * columns) + column];
                    sum += value;
                    count++;
                    lowest = MathF.Min(lowest, value);
                }
            }

            return count == 0 ? (0f, 0f) : (sum / count, lowest);
        }

        /// <summary>
        /// Průsečík paprsku (z kamery přes myš) s viditelným povrchem (terén i hladina).
        /// </summary>
        /// <remarks>
        /// Technika „ray marching“ s půlením: paprsek se zkouší po malých krocích, dokud se
        /// neocitne pod povrchem, a místo přechodu se upřesní půlením intervalu. Prochází se
        /// jen vrstva mezi nejvyšším a nejnižším bodem terénu – pár dlaždic, ne celá mapa.
        /// </remarks>
        /// <returns>False, když paprsek nemíří dolů (zemi nikdy nepotká).</returns>
        public bool TryRaycast(float ox, float oy, float oz, float dx, float dy, float dz, out float x, out float y, out float z)
        {
            x = 0;
            y = 0;
            z = 0;
            if (dy >= -1e-6f)
            {
                return false;
            }

            float enter = MathF.Max(0f, (MaxHeight + Margin - oy) / dy);
            float leave = MathF.Max(enter, (MinHeight - Margin - oy) / dy);
            float horizontal = MathF.Sqrt((dx * dx) + (dz * dz)) * (leave - enter);
            int steps = Math.Clamp((int)MathF.Ceiling(horizontal / RayStep), 1, MaxRaySteps);
            float above = enter;
            float below = leave;
            for (int i = 1; i <= steps; i++)
            {
                float t = enter + ((leave - enter) * i / steps);
                if (IsBelow(t))
                {
                    below = t;
                    break;
                }

                above = t;
            }

            for (int i = 0; i < RayBisections; i++)
            {
                float middle = (above + below) / 2f;
                if (IsBelow(middle))
                {
                    below = middle;
                }
                else
                {
                    above = middle;
                }
            }

            x = ox + (dx * below);
            z = oz + (dz * below);
            y = SurfaceAt(x, z);
            return true;

            bool IsBelow(float t) => oy + (dy * t) <= SurfaceAt(ox + (dx * t), oz + (dz * t));
        }

        private bool IsWater(float x, float z)
        {
            int tx = Math.Clamp((int)MathF.Floor(x), 0, width - 1);
            int tz = Math.Clamp((int)MathF.Floor(z), 0, height - 1);
            return IsWaterLook(looks[(tz * width) + tx]);
        }

        private static bool IsWaterLook(TerrainLook look) => look is TerrainLook.ShallowWater or TerrainLook.DeepWater;

        private float Corner(int x, int y) => hills.GetCorner(x, y) / (float)MapHeightLayer.CentimetresPerMetre;

        /// <summary>
        /// Výška bodu mřížky ze všech dlaždic, které se ho dotýkají (střed 1, hrana 2, roh 4).
        /// Dotýká-li se souše, zůstane na úrovni souše – břeh i pata skály se vejdou do vodní
        /// a skalní dlaždice, takže průchozí zem je rovná. Voda = průměr úrovní (plynulý
        /// přechod), skála stoupá podle vzdálenosti od svého kraje (<see cref="RockAt"/>).
        /// </summary>
        private float ComputePoint(int column, int row, TerrainLookData data)
        {
            int x1 = column / PointsPerTile;
            int y1 = row / PointsPerTile;
            int x0 = column % PointsPerTile == 0 ? x1 - 1 : x1;
            int y0 = row % PointsPerTile == 0 ? y1 - 1 : y1;
            float hill = HillAt(column / (float)PointsPerTile, row / (float)PointsPerTile);
            float sum = 0;
            int count = 0;
            bool rock = false;
            for (int y = Math.Max(0, y0); y <= Math.Min(height - 1, y1); y++)
            {
                for (int x = Math.Max(0, x0); x <= Math.Min(width - 1, x1); x++)
                {
                    TerrainLook look = looks[(y * width) + x];
                    if (look == TerrainLook.Ground)
                    {
                        return hill;
                    }

                    rock |= look == TerrainLook.Blocked;
                    sum -= PositionInterpolator.ToFloat(look == TerrainLook.DeepWater ? data.DeepDepth : data.ShallowDepth);
                    count++;
                }
            }

            // Na hranici skály s vodou je vzdálenost od kraje 0, takže vyjde úroveň země.
            return rock ? hill + RockAt(column, row, data) : sum / count;
        }

        /// <summary>
        /// Výška skály nad zemí: na kraji 0, do plné výšky vystoupá po
        /// <c>rock_slope_tiles</c> dlaždicích.
        /// </summary>
        /// <remarks>
        /// Technika „pole vzdáleností“ (distance field): výška je funkcí vzdálenosti od kraje,
        /// takže svah navazuje na zem a obrys schodů z dlaždic se uvnitř zaoblí. Čtvrtina
        /// sinusoidy stoupá u paty rychleji a nahoře se vyrovná – i úzká zeď, která do plné
        /// výšky nedojde, tak zůstane zřetelnou překážkou.
        /// </remarks>
        private float RockAt(int column, int row, TerrainLookData data)
        {
            float slope = PositionInterpolator.ToFloat(data.RockSlopeTiles);
            float x = column / (float)PointsPerTile;
            float y = row / (float)PointsPerTile;
            float nearest = slope;
            for (int ty = Math.Max(0, (int)MathF.Floor(y - slope)); ty <= Math.Min(height - 1, (int)(y + slope)); ty++)
            {
                for (int tx = Math.Max(0, (int)MathF.Floor(x - slope)); tx <= Math.Min(width - 1, (int)(x + slope)); tx++)
                {
                    if (looks[(ty * width) + tx] != TerrainLook.Blocked)
                    {
                        // Vzdálenost od nejbližšího bodu dlaždice, která není skála.
                        float dx = MathF.Max(0f, MathF.Max(tx - x, x - tx - 1));
                        float dy = MathF.Max(0f, MathF.Max(ty - y, y - ty - 1));
                        nearest = MathF.Min(nearest, MathF.Sqrt((dx * dx) + (dy * dy)));
                    }
                }
            }

            float noise = ((1f - RockDetailShare) * SmoothNoise(x / RockWave, y / RockWave))
                + (RockDetailShare * SmoothNoise(x / RockDetailWave, y / RockDetailWave));
            float top = PositionInterpolator.ToFloat(data.RockHeight) + (noise * PositionInterpolator.ToFloat(data.RockNoise));
            return top * MathF.Sin(MathF.PI / 2f * nearest / slope);
        }

        /// <summary>
        /// Plynulý šum 0–1 („value noise“): náhodné hodnoty jen v celých bodech, mezi nimi
        /// hladký přechod. Náhoda v každém bodě sítě zvlášť dělala ze skal ostré hroty.
        /// </summary>
        private static float SmoothNoise(float x, float y)
        {
            int cx = (int)x;
            int cy = (int)y;
            float fx = x - cx;
            float fy = y - cy;
            fx = fx * fx * (3f - (2f * fx));
            fy = fy * fy * (3f - (2f * fy));
            float top = Noise(cx, cy) + ((Noise(cx + 1, cy) - Noise(cx, cy)) * fx);
            float bottom = Noise(cx, cy + 1) + ((Noise(cx + 1, cy + 1) - Noise(cx, cy + 1)) * fx);
            return top + ((bottom - top) * fy);
        }

        /// <summary>
        /// Šum 0–1 jen z pozice (hash souřadnic): stejný při každém spuštění i na každém
        /// počítači, bez generátoru náhody a jeho stavu.
        /// </summary>
        private static float Noise(int column, int row)
        {
            unchecked
            {
                uint hash = ((uint)column * 374761393u) + ((uint)row * 668265263u);
                hash = (hash ^ (hash >> 13)) * 1274126177u;
                return ((hash ^ (hash >> 16)) & 0xFFFF) / (float)0xFFFF;
            }
        }

        /// <summary>
        /// Způsoby pohybu podle dat: bez hledání cesty letí; kdo smí do hluboké vody, plave –
        /// a smí-li i na souš (hybrid), brodí se; ostatní chodí.
        /// </summary>
        private static UnitGroundMode[] ClassifyMovement(MovementRules movement, TerrainLook[] byTerrain)
        {
            var modes = new UnitGroundMode[movement.MovementTypes.Count];
            for (int m = 0; m < modes.Length; m++)
            {
                if (!movement.MovementTypes[m].UsesPathfinding)
                {
                    modes[m] = UnitGroundMode.Fly;
                    continue;
                }

                bool deep = false;
                bool land = false;
                for (int t = 0; t < byTerrain.Length; t++)
                {
                    deep |= byTerrain[t] == TerrainLook.DeepWater && movement.IsPassable(m, t);
                    land |= byTerrain[t] == TerrainLook.Ground && movement.IsPassable(m, t);
                }

                modes[m] = !deep ? UnitGroundMode.Walk : land ? UnitGroundMode.Wade : UnitGroundMode.Float;
            }

            return modes;
        }
    }
}
