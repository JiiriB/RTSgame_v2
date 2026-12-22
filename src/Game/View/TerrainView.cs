using System.Runtime.InteropServices;
using Godot;
using Rts.Game.Logic;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.View
{
    /// <summary>
    /// Kreslí terén (splatmap shader nad grafickou vrstvou mapy) a vodu (vlastní shader
    /// nad herní vrstvou) a drží texturu mlhy války, kterou oba shadery používají.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Terén je síť rozdělená na kusy (chunky) 32 × 32 dlaždic. Všechny kusy sdílejí
    /// JEDNU plochou mřížku a výšku jim dá až vertex shader z výškové textury
    /// (technika „heightmap displacement“) – mapa 512 × 512 tak nepotřebuje milion
    /// vrcholů v paměti, jen texturu. Godot kusy mimo obrazovku nekreslí (frustum
    /// culling); musí ale znát jejich skutečnou výšku, proto <c>CustomAabb</c>.
    /// Voda je dál jedna rovina, protože hladina je všude stejně vysoko.
    /// </para>
    /// <para>
    /// Textury povrchů: když soubor z <c>surfaces.json</c> (<c>res://assets/terrain/…</c>)
    /// existuje, použije se. Jinak se vyrobí ZÁSTUPNÁ textura – šum v barvě povrchu
    /// (<see cref="SurfaceDef.Color"/>). Repozitář tak nepotřebuje binární obrázky
    /// a skutečné textury stačí později jen nakopírovat.
    /// </para>
    /// </remarks>
    public partial class TerrainView : Node3D
    {
        /// <summary>Strana zástupné textury povrchu v pixelech.</summary>
        private const int PlaceholderTextureSize = 128;

        /// <summary>Strana kusu terénu v dlaždicích.</summary>
        private const int ChunkTiles = 32;

        /// <summary>Síla šumu zástupné textury: jas 1 ± tolik.</summary>
        private const float PlaceholderNoiseAmount = 0.18f;

        private byte[] fogBytes = System.Array.Empty<byte>();
        private Image fogImage = null!;
        private ImageTexture fogTexture = null!;
        private int width;
        private int height;

        /// <summary>Poslední vyplněná mlha (bajt na dlaždici) – čte ji i kreslení objektů.</summary>
        public byte[] FogBytes => fogBytes;

        /// <summary>
        /// Postaví terén a vodu pro mapu. Volá se jednou po načtení zápasu.
        /// </summary>
        /// <remarks>VÝKON: závisí na velikosti mapy – textury mají pixel na dlaždici (jednou při načtení).</remarks>
        public void Build(Map map, MapSurfaceLayer surfaces, TerrainHeights heights)
        {
            width = map.Width;
            height = map.Height;
            var mapSize = new Vector2(width, height);

            ImageTexture surfaceIndex = ImageTexture.CreateFromImage(
                Image.CreateFromData(width, height, false, Image.Format.R8, TerrainImages.BuildSurfaceIndices(surfaces, map)));
            ImageTexture terrainLook = ImageTexture.CreateFromImage(
                Image.CreateFromData(width, height, false, Image.Format.Rg8, TerrainImages.BuildTerrainLook(map)));

            fogBytes = new byte[width * height];
            System.Array.Fill(fogBytes, TerrainImages.FogVisible);
            fogImage = Image.CreateFromData(width, height, false, Image.Format.R8, fogBytes);
            fogTexture = ImageTexture.CreateFromImage(fogImage);

            // Výška jako textura s plnou přesností (R32F), bod na ½ dlaždice.
            ImageTexture heightMap = ImageTexture.CreateFromImage(Image.CreateFromData(
                heights.Columns, heights.Rows, false, Image.Format.Rf, MemoryMarshal.AsBytes(heights.Points).ToArray()));

            var terrainMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/terrain_splat.gdshader") };
            terrainMaterial.SetShaderParameter("surface_index", surfaceIndex);
            terrainMaterial.SetShaderParameter("terrain_look", terrainLook);
            terrainMaterial.SetShaderParameter("fog", fogTexture);
            terrainMaterial.SetShaderParameter("surface_albedo", BuildSurfaceTextures(surfaces.Catalog));
            terrainMaterial.SetShaderParameter("map_size", mapSize);
            terrainMaterial.SetShaderParameter("height_map", heightMap);
            terrainMaterial.SetShaderParameter("water_level", heights.WaterLevel);
            AddChunks(terrainMaterial, heights);

            var waterMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/water.gdshader") };
            waterMaterial.SetShaderParameter("terrain_look", terrainLook);
            waterMaterial.SetShaderParameter("fog", fogTexture);
            waterMaterial.SetShaderParameter("map_size", mapSize);
            waterMaterial.SetShaderParameter("height_map", heightMap);
            AddChild(CreatePlane(mapSize, heights.WaterLevel, waterMaterial, "Water"));
        }

        /// <summary>
        /// Přepočítá mlhu z pohledu týmu a pošle ji na GPU. Volá se po kroku simulace
        /// (10× za sekundu) a při přepnutí týmu v ladicím panelu – ne každý snímek.
        /// </summary>
        public void UpdateFog(World world, int team)
        {
            TerrainImages.FillFog(world, team, fogBytes);
            fogImage.SetData(width, height, false, Image.Format.R8, fogBytes);
            fogTexture.Update(fogImage);
        }

        /// <summary>Rozmístí kusy terénu; přesah za okraj mapy srovná shader na okraj.</summary>
        private void AddChunks(Material material, TerrainHeights heights)
        {
            ArrayMesh mesh = CreateChunkMesh();
            for (int z = 0; z < height; z += ChunkTiles)
            {
                for (int x = 0; x < width; x += ChunkTiles)
                {
                    AddChild(new MeshInstance3D
                    {
                        Name = "Terrain_" + x + "_" + z,
                        Mesh = mesh,
                        Position = new Vector3(x, 0, z),
                        MaterialOverride = material,
                        CustomAabb = new Aabb(new Vector3(0, heights.MinHeight, 0), new Vector3(ChunkTiles, heights.MaxHeight - heights.MinHeight, ChunkTiles)),
                    });
                }
            }
        }

        /// <summary>
        /// Plochá mřížka kusu s bodem na ½ dlaždice. Úhlopříčka čtverce vede z pravého
        /// horního do levého dolního bodu – STEJNĚ jako v <see cref="TerrainHeights.HeightAt"/>,
        /// jinak by jednotky na svahu nestály přesně na nakresleném terénu.
        /// </summary>
        private static ArrayMesh CreateChunkMesh()
        {
            const int Cells = ChunkTiles * TerrainHeights.PointsPerTile;
            const int Side = Cells + 1;
            var vertices = new Vector3[Side * Side];
            for (int row = 0; row < Side; row++)
            {
                for (int column = 0; column < Side; column++)
                {
                    vertices[(row * Side) + column] = new Vector3(column, 0, row) / TerrainHeights.PointsPerTile;
                }
            }

            var indices = new int[Cells * Cells * 6];
            int i = 0;
            for (int row = 0; row < Cells; row++)
            {
                for (int column = 0; column < Cells; column++)
                {
                    int a = (row * Side) + column;
                    int b = a + 1;
                    int c = a + Side;
                    int d = c + 1;

                    // Godot: přední strana = vrcholy po směru hodin při pohledu shora.
                    indices[i++] = a;
                    indices[i++] = b;
                    indices[i++] = c;
                    indices[i++] = b;
                    indices[i++] = d;
                    indices[i++] = c;
                }
            }

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.Index] = indices;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }

        /// <summary>Rovina přes celou mapu: roh [0, 0] mapy = počátek, dlaždice [x, y] = čtverec x..x+1, z = y..y+1.</summary>
        private static MeshInstance3D CreatePlane(Vector2 size, float y, Material material, string name)
        {
            return new MeshInstance3D
            {
                Name = name,
                Mesh = new PlaneMesh { Size = size },
                Position = new Vector3(size.X / 2f, y, size.Y / 2f),
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
        }

        /// <summary>Pole textur povrchů: vrstva i = povrch i z <c>surfaces.json</c>.</summary>
        private static Texture2DArray BuildSurfaceTextures(SurfaceCatalog catalog)
        {
            var images = new Godot.Collections.Array<Image>();
            for (int i = 0; i < catalog.Surfaces.Count; i++)
            {
                images.Add(LoadOrCreateSurfaceImage(catalog.Surfaces[i], i));
            }

            var array = new Texture2DArray();
            Error error = array.CreateFromImages(images);
            if (error != Error.Ok)
            {
                GD.PushError("Pole textur povrchů se nepodařilo vytvořit: " + error);
            }

            return array;
        }

        /// <summary>
        /// Textura povrchu ze souboru, nebo zástupná (šum v barvě povrchu).
        /// Všechny vrstvy pole musí mít stejný rozměr a formát – proto se převádí.
        /// </summary>
        private static Image LoadOrCreateSurfaceImage(SurfaceDef surface, int index)
        {
            Image image;
            if (surface.AlbedoTexture.Length > 0 && ResourceLoader.Exists(surface.AlbedoTexture))
            {
                image = GD.Load<Texture2D>(surface.AlbedoTexture).GetImage();
                image.Decompress();
                image.Resize(PlaceholderTextureSize, PlaceholderTextureSize);
            }
            else
            {
                image = CreatePlaceholder(surface, index);
            }

            image.Convert(Image.Format.Rgba8);
            image.GenerateMipmaps();
            return image;
        }

        /// <summary>
        /// Zástupná textura: bezešvý šum (FastNoiseLite) obarvený barvou povrchu.
        /// Bezešvý („seamless“) proto, že se textura opakuje po celé mapě – jinak
        /// by byly vidět hrany čtverců.
        /// </summary>
        private static Image CreatePlaceholder(SurfaceDef surface, int index)
        {
            RgbColor tint = RgbColor.FromHex(surface.Color, PlayerPalette.Neutral);
            var noise = new FastNoiseLite
            {
                Seed = index + 1,
                Frequency = 0.08f,
                FractalOctaves = 3,
            };
            Image grey = noise.GetSeamlessImage(PlaceholderTextureSize, PlaceholderTextureSize);
            var image = Image.CreateEmpty(PlaceholderTextureSize, PlaceholderTextureSize, false, Image.Format.Rgba8);
            for (int y = 0; y < PlaceholderTextureSize; y++)
            {
                for (int x = 0; x < PlaceholderTextureSize; x++)
                {
                    float n = grey.GetPixel(x, y).R;
                    float factor = 1f + ((n - 0.5f) * 2f * PlaceholderNoiseAmount);
                    RgbColor c = tint.Scale(factor);
                    image.SetPixel(x, y, new Color(c.R, c.G, c.B));
                }
            }

            return image;
        }
    }
}
