using System;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Převádí mapu na bajtová pole, ze kterých prezentace vyrobí textury pro shadery:
    /// indexy povrchů (splatmap), typ vody / skály (herní vrstva) a mlhu války.
    /// </summary>
    /// <remarks>
    /// Všechna pole jsou po řádcích: bajt dlaždice [x, y] je na indexu
    /// <c>y · šířka + x</c> – stejné pořadí, v jakém Godot čte data obrázku
    /// (<c>Image.CreateFromData</c>), takže pixel [x, y] textury = dlaždice [x, y].
    /// </remarks>
    public static class TerrainImages
    {
        /// <summary>Bajt kanálu R ve <see cref="BuildTerrainLook"/>: souš.</summary>
        public const byte WaterNone = 0;

        /// <summary>Bajt kanálu R ve <see cref="BuildTerrainLook"/>: mělká voda.</summary>
        public const byte WaterShallow = 128;

        /// <summary>Bajt kanálu R ve <see cref="BuildTerrainLook"/>: hluboká voda.</summary>
        public const byte WaterDeep = 255;

        /// <summary>Bajt kanálu G ve <see cref="BuildTerrainLook"/>: neprůchozí terén (skály).</summary>
        public const byte BlockedMark = 255;

        /// <summary>Mlha: neprozkoumaná dlaždice (černá).</summary>
        public const byte FogUnexplored = 0;

        /// <summary>Mlha: prozkoumaná, teď neviděná dlaždice (ztmavená).</summary>
        public const byte FogExplored = 110;

        /// <summary>Mlha: viditelná dlaždice (plný jas).</summary>
        public const byte FogVisible = 255;

        /// <summary>
        /// Index povrchu každé dlaždice (formát R8) – „indexová splatmapa“
        /// pro shader terénu.
        /// </summary>
        /// <exception cref="ArgumentException">Když grafická vrstva nemá rozměry herní mapy.</exception>
        /// <remarks>VÝKON: závisí na velikosti mapy – jednou při načtení.</remarks>
        public static byte[] BuildSurfaceIndices(MapSurfaceLayer layer, Map map)
        {
            if (layer.Width != map.Width || layer.Height != map.Height)
            {
                throw new ArgumentException(
                    "Grafická vrstva má " + layer.Width + " × " + layer.Height + " dlaždic, mapa " + map.Width + " × " + map.Height + ".",
                    nameof(layer));
            }

            var data = new byte[map.Width * map.Height];
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    data[(y * map.Width) + x] = (byte)layer.GetSurface(x, y);
                }
            }

            return data;
        }

        /// <summary>
        /// Vzhled HERNÍ vrstvy (formát RG8, 2 bajty na dlaždici): R = voda
        /// (<see cref="WaterNone"/> / <see cref="WaterShallow"/> / <see cref="WaterDeep"/>),
        /// G = neprůchozí terén (<see cref="BlockedMark"/>).
        /// </summary>
        /// <remarks>
        /// Voda a skály se kreslí podle herní vrstvy, ne podle povrchu: hráč
        /// musí vidět, kudy jednotka projde. VÝKON: závisí na velikosti mapy –
        /// jednou při načtení (terén je statický).
        /// </remarks>
        public static byte[] BuildTerrainLook(Map map)
        {
            // Převod typů terénu → vzhled jen jednou (typů je pár, dlaždic statisíce).
            int terrainCount = map.Movement.TerrainTypes.Count;
            var looks = new TerrainLook[terrainCount];
            for (int i = 0; i < terrainCount; i++)
            {
                looks[i] = TerrainLooks.FromTerrainId(map.Movement.TerrainTypes[i].Id);
            }

            var data = new byte[map.Width * map.Height * 2];
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    int index = ((y * map.Width) + x) * 2;
                    TerrainLook look = looks[map.GetTerrain(x, y)];
                    data[index] = look switch
                    {
                        TerrainLook.ShallowWater => WaterShallow,
                        TerrainLook.DeepWater => WaterDeep,
                        _ => WaterNone,
                    };
                    data[index + 1] = look == TerrainLook.Blocked ? BlockedMark : (byte)0;
                }
            }

            return data;
        }

        /// <summary>
        /// Vyplní mlhu války z pohledu týmu (formát R8): <see cref="FogUnexplored"/>,
        /// <see cref="FogExplored"/> nebo <see cref="FogVisible"/>.
        /// </summary>
        /// <param name="world">Svět (čte se jen <see cref="World.Fog"/>).</param>
        /// <param name="team">Tým, nebo <see cref="ViewerPerspective.NoFog"/> = vše viditelné.</param>
        /// <param name="target">Pole o velikosti šířka × výška mapy.</param>
        /// <remarks>
        /// VÝKON: závisí na velikosti mapy – projde všechny dlaždice (512 × 512 =
        /// 262 144 dotazů). Volá se jen po kroku simulace (10× za sekundu), ne každý
        /// snímek. Pokud by to bylo málo, dá se přepočítávat jen okolí jednotek, které
        /// se pohnuly – stejně jako to dělá simulace (úkol 3.6).
        /// </remarks>
        public static void FillFog(World world, int team, byte[] target)
        {
            Map map = world.Map;
            if (target.Length != map.Width * map.Height)
            {
                throw new ArgumentException("Pole mlhy má špatnou velikost.", nameof(target));
            }

            if (team == ViewerPerspective.NoFog)
            {
                Array.Fill(target, FogVisible);
                return;
            }

            FogOfWar fog = world.Fog;
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    target[(y * map.Width) + x] = fog.GetVisibility(team, new TileCoord(x, y)) switch
                    {
                        TileVisibility.Visible => FogVisible,
                        TileVisibility.Explored => FogExplored,
                        _ => FogUnexplored,
                    };
                }
            }
        }
    }
}
