using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Game.Logic;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Game.Tests
{
    /// <summary>
    /// Testy minimapy z úkolu 6.5: převody pixel ↔ mapa (<see cref="MinimapMath"/>) a obraz
    /// (<see cref="MinimapImage"/>) – hlavně že neprozradí nic z mlhy války.
    /// </summary>
    public class MinimapTests
    {
        private const int Me = 0;
        private const int Enemy = 1;

        /// <summary>Strana značky jednotky v testech (dlaždice).</summary>
        private const int UnitTiles = 3;

        private static GameSession CreateSession(string map = TestMaps.TwoPlayerMapFile)
        {
            var session = new GameSession(RepoPaths.DataDirectory, map, 42, Me);
            session.RunTick();
            return session;
        }

        /// <summary>Vykreslí minimapu stejně jako hra: mlha a nakreslené objekty z pohledu relace.</summary>
        private static MinimapImage Render(GameSession session, out byte[] fog)
        {
            Map map = session.Map;
            fog = new byte[map.Width * map.Height];
            TerrainImages.FillFog(session.World, session.Viewer.FogTeam, fog);
            var objects = new List<StaticObjectInfo>();
            StaticObjectCollector.Collect(session.World, session.Viewer, objects);
            byte[] visibility = fog;
            objects.RemoveAll(info => !StaticObjectCollector.IsShown(info, visibility, map.Width));

            var image = new MinimapImage(map, session.Surfaces);
            image.Render(session.World, session.Viewer, fog, objects, UnitTiles, 2);
            return image;
        }

        private static (byte, byte, byte) Bytes(RgbColor color)
            => ((byte)(color.R * 255f), (byte)(color.G * 255f), (byte)(color.B * 255f));

        /// <summary>
        /// Nečtvercová mapa se do čtverce vejde celá, se zachovaným poměrem stran
        /// a vystředěná – roztažená mapa by zkreslila vzdálenosti.
        /// </summary>
        [Fact]
        public void FitMap_KeepsAspectAndCenters()
        {
            HudRect rect = MinimapMath.FitMap(200, 200, 512, 256);
            Assert.Equal(200, rect.Width);
            Assert.Equal(100, rect.Height);
            Assert.Equal(0, rect.X);
            Assert.Equal(50, rect.Y);
        }

        /// <summary>
        /// Převod tam a zpět vrátí stejný bod: klik na značku jednotky míří na místo, kde
        /// jednotka opravdu je. Klik mimo obraz se ořízne na okraj mapy.
        /// </summary>
        [Fact]
        public void PixelAndMap_RoundTrip_AndClamp()
        {
            HudRect rect = MinimapMath.FitMap(225, 225, 512, 256);
            (float px, float py) = MinimapMath.ToPixel(400, 30, rect, 512, 256);
            (float x, float z) = MinimapMath.ToMap(px, py, rect, 512, 256);
            Assert.Equal(400, x, 2);
            Assert.Equal(30, z, 2);
            Assert.Equal((0f, 256f), MinimapMath.ToMap(-50, 999, rect, 512, 256));
        }

        /// <summary>Na velké mapě je značka větší v dlaždicích, aby na obrazovce nezmizela.</summary>
        [Fact]
        public void MarkTiles_GrowWithMap()
        {
            var rect = new HudRect(0, 0, 200, 200);
            Assert.Equal(4, MinimapMath.MarkTiles(3, rect, 256));
            Assert.Equal(8, MinimapMath.MarkTiles(3, rect, 512));
            Assert.Equal(1, MinimapMath.MarkTiles(1, rect, 128));
        }

        /// <summary>
        /// Vlastní jednotka a budova svítí barvou hráče; neprozkoumaná dlaždice bez
        /// vlastních objektů v okolí je černá.
        /// </summary>
        [Fact]
        public void OwnObjects_InPlayerColor_UnexploredIsBlack()
        {
            GameSession session = CreateSession();
            MinimapImage image = Render(session, out byte[] fog);

            (byte, byte, byte) mine = Bytes(PlayerPalette.Get(Me));
            foreach (Entity unit in session.World.Entities.Where(entity => entity.OwnerId == Me))
            {
                TileCoord tile = TileCoord.FromPosition(unit.Position);
                Assert.Equal(mine, image.GetPixel(tile.X, tile.Y));
            }

            Building main = session.World.Buildings.First(building => building.OwnerId == Me);
            Assert.Equal(mine, image.GetPixel(main.Origin.X + (main.Width / 2), main.Origin.Y + (main.Height / 2)));

            TileCoord enemyStart = session.Map.StartPositions[Enemy];
            Assert.Equal(TerrainImages.FogUnexplored, fog[(enemyStart.Y * session.Map.Width) + enemyStart.X]);
            Assert.Equal((0, 0, 0), image.GetPixel(enemyStart.X, enemyStart.Y));
        }

        /// <summary>
        /// Mlha války: nepřítel v mlze na minimapě není vůbec, bez mlhy (ladění) ano.
        /// Bez druhé části by první prošla i s minimapou, která nepřátele nikdy nekreslí.
        /// </summary>
        [Fact]
        public void EnemyInFog_IsHidden()
        {
            GameSession session = CreateSession();
            (byte, byte, byte) enemy = Bytes(PlayerPalette.Get(Enemy));

            Assert.False(HasColor(Render(session, out _), enemy));
            session.Viewer.FogTeam = ViewerPerspective.NoFog;
            Assert.True(HasColor(Render(session, out _), enemy));
        }

        /// <summary>Prozkoumané, ale neviděné místo je tmavší než viditelné (stejný poměr jako na mapě).</summary>
        [Fact]
        public void ExploredTile_IsDimmed()
        {
            GameSession session = CreateSession();
            Map map = session.Map;
            var nothing = new List<StaticObjectInfo>();
            var fog = new byte[map.Width * map.Height];
            var image = new MinimapImage(map, session.Surfaces);

            // Roh mapy: nikdo tam nestojí, barvu určuje jen terén a mlha.
            Array.Fill(fog, TerrainImages.FogVisible);
            image.Render(session.World, session.Viewer, fog, nothing, 1, 1);
            (byte r, byte g, byte b) = image.GetPixel(0, 0);
            Array.Fill(fog, TerrainImages.FogExplored);
            image.Render(session.World, session.Viewer, fog, nothing, 1, 1);

            Assert.True(r + g + b > 0);
            Assert.Equal(((byte)(r * 110 / 255), (byte)(g * 110 / 255), (byte)(b * 110 / 255)), image.GetPixel(0, 0));
        }

        /// <summary>
        /// Mapa 512 × 512 s osmi hráči se vykreslí a čtení stavu nezmění hash – prezentace
        /// nesmí zápas ovlivnit (jinak desync).
        /// </summary>
        [Fact]
        public void LargeMap_Renders_WithoutChangingState()
        {
            GameSession session = CreateSession(TestMaps.EightPlayerMapFile);
            ulong before = session.World.ComputeHash();
            MinimapImage image = Render(session, out _);

            Assert.Equal(512 * 512 * MinimapImage.BytesPerPixel, image.Pixels.Length);
            Assert.True(HasColor(image, Bytes(PlayerPalette.Get(Me))));
            Assert.Equal(before, session.World.ComputeHash());
        }

        private static bool HasColor(MinimapImage image, (byte, byte, byte) color)
        {
            for (int y = 0; y < image.Height; y++)
            {
                for (int x = 0; x < image.Width; x++)
                {
                    if (image.GetPixel(x, y) == color)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
