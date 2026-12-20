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
    /// Terén i voda jsou jediná plochá rovina přes celou mapu (2 trojúhelníky) –
    /// veškerá práce je v pixel shaderu, který si dlaždice čte z textur. Na mapě
    /// 512 × 512 je to výrazně levnější než síť s vrcholem na každé dlaždici.
    /// Výška terénu je zatím jen vizuální a není (CLAUDE.md) – až přijde, rovina
    /// dostane víc vrcholů a výšku z textury.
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

        /// <summary>Výška hladiny nad terénem (aby se roviny nepraly o hloubku – z-fighting).</summary>
        private const float WaterLevel = 0.03f;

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
        public void Build(Map map, MapSurfaceLayer surfaces)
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

            var terrainMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/terrain_splat.gdshader") };
            terrainMaterial.SetShaderParameter("surface_index", surfaceIndex);
            terrainMaterial.SetShaderParameter("terrain_look", terrainLook);
            terrainMaterial.SetShaderParameter("fog", fogTexture);
            terrainMaterial.SetShaderParameter("surface_albedo", BuildSurfaceTextures(surfaces.Catalog));
            terrainMaterial.SetShaderParameter("map_size", mapSize);
            AddChild(CreatePlane(mapSize, 0f, terrainMaterial, "Terrain"));

            var waterMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/water.gdshader") };
            waterMaterial.SetShaderParameter("terrain_look", terrainLook);
            waterMaterial.SetShaderParameter("fog", fogTexture);
            waterMaterial.SetShaderParameter("map_size", mapSize);
            AddChild(CreatePlane(mapSize, WaterLevel, waterMaterial, "Water"));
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
