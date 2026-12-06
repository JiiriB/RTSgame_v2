using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Testy grafické vrstvy mapy: katalog povrchů (<c>surfaces.json</c>),
    /// načtení sekce <c>[visual.surface]</c> a hlavně ODDĚLENÍ od simulace –
    /// změna vzhledu nesmí změnit hash stavu.
    /// </summary>
    public class MapSurfaceLayerTests
    {
        private const string SurfacesFile = "surfaces.json";
        private const string SurfaceHeader = "[visual.surface]";
        private const int Small = Map.MinSideTiles;

        /// <summary>Počet kroků simulace v testu nezávislosti hashe.</summary>
        private const int Ticks = 200;

        private static SurfaceCatalog Catalog => SurfaceCatalog.Load(RepoPaths.DataDirectory);

        /// <summary>
        /// HLAVNÍ TEST ODDĚLENÍ VRSTEV (CLAUDE.md, sekce 4): skutečná mapa
        /// s jinou grafickou vrstvou (všude sníh), nebo úplně bez ní, dává
        /// stejný otisk mapy a stejný hash stavu – na začátku i po 200 krocích
        /// se stejnými Commandy.
        /// Proč je to důležité: hráči mohou mít mapu s jinými texturami, grafik může
        /// mapu „přemalovat“ – a multiplayer se kvůli tomu nesmí rozejít (desync).
        /// </summary>
        [Fact]
        public void ChangingVisualLayer_DoesNotChangeStateHash()
        {
            string original = File.ReadAllText(TestMaps.RepoMapPath(TestMaps.TwoPlayerMapFile));
            string allSnow = ReplaceVisualLayer(original, c => 'n');
            string withoutVisual = original.Substring(0, original.IndexOf(SurfaceHeader, StringComparison.Ordinal));
            Assert.NotEqual(original, allSnow);

            // Grafická vrstva se skutečně změnila – prezentace by mapu kreslila jinak.
            Assert.Equal("grass", MapSurfaceLoader.Parse(original, "a.map", Catalog).GetSurfaceDef(40, 30).Id);
            Assert.Equal("snow", MapSurfaceLoader.Parse(allSnow, "b.map", Catalog).GetSurfaceDef(40, 30).Id);

            Map mapA = TestMaps.Parse(original);
            Map mapB = TestMaps.Parse(allSnow);
            Map mapC = TestMaps.Parse(withoutVisual);
            Assert.Equal(mapA.Fingerprint, mapB.Fingerprint);
            Assert.Equal(mapA.Fingerprint, mapC.Fingerprint);

            List<ulong> hashesA = RunMatch(mapA);
            Assert.Equal(hashesA, RunMatch(mapB));
            Assert.Equal(hashesA, RunMatch(mapC));
        }

        /// <summary>
        /// KONTROLA, ŽE PŘEDCHOZÍ TEST NENÍ SLEPÝ: změna HERNÍ vrstvy se projeví.
        /// Jiný typ ložiska změní hash stavu (ložiska jsou dynamický stav),
        /// jiný terén změní otisk mapy (terén v hashi stavu záměrně není).
        /// </summary>
        [Fact]
        public void ChangingGameLayer_IsDetected()
        {
            string original = File.ReadAllText(TestMaps.RepoMapPath(TestMaps.TwoPlayerMapFile));
            // Pozor na konce řádků: git na Windows může soubor převést na CRLF,
            // proto se „\r“ ořezává a nehledá se „[terrain]\n“ doslova.
            string firstDeposit = original.Split('\n').First(line => line.StartsWith("gold_mine_large ", StringComparison.Ordinal)).TrimEnd('\r');
            string otherType = original.Replace(firstDeposit, "iron_mine_large" + firstDeposit.Substring("gold_mine_large".Length), StringComparison.Ordinal);

            int terrainStart = original.IndexOf('\n', original.IndexOf("[terrain]", StringComparison.Ordinal)) + 1;
            Assert.Equal('.', original[terrainStart]);
            string rocky = original.Substring(0, terrainStart) + "#" + original.Substring(terrainStart + 1);

            Map map = TestMaps.Parse(original);
            Assert.NotEqual(new World(1, map).ComputeHash(), new World(1, TestMaps.Parse(otherType)).ComputeHash());
            Assert.NotEqual(map.Fingerprint, TestMaps.Parse(rocky).Fingerprint);
        }

        /// <summary>
        /// Skutečný katalog obsahuje povrchy z CLAUDE.md (tráva, poušť, hlína,
        /// sníh, kamení, bahno) s texturami v projektu Godot.
        /// </summary>
        [Fact]
        public void RealCatalog_HasPrototypeSurfaces()
        {
            SurfaceCatalog catalog = Catalog;
            foreach (string id in new[] { "grass", "desert", "dirt", "snow", "rocks", "mud" })
            {
                int index = catalog.IndexOf(id);
                Assert.True(index >= 0, "Chybí povrch " + id + ".");
                Assert.StartsWith("res://", catalog.Surfaces[index].AlbedoTexture, StringComparison.Ordinal);
                Assert.True(catalog.TryGetBySymbol(catalog.Surfaces[index].Symbol, out int bySymbol));
                Assert.Equal(index, bySymbol);
            }
        }

        /// <summary>Povrch se čte po dlaždicích stejně jako terén (první řádek = Y 0).</summary>
        [Fact]
        public void SurfaceLayer_IsReadPerTile()
        {
            var builder = new MapTextBuilder(Small, 140) { Surface = (x, y) => x == 3 && y == 9 ? 'm' : (y > 100 ? 'n' : 'g') };
            MapSurfaceLayer layer = MapSurfaceLoader.Parse(builder.Build(), "test.map", Catalog);

            Assert.Equal(Small, layer.Width);
            Assert.Equal(140, layer.Height);
            Assert.Equal("mud", layer.GetSurfaceDef(3, 9).Id);
            Assert.Equal("grass", layer.GetSurfaceDef(9, 3).Id);
            Assert.Equal("snow", layer.GetSurfaceDef(0, 139).Id);
            Assert.Throws<ArgumentOutOfRangeException>(() => layer.GetSurface(Small, 0));
        }

        /// <summary>
        /// Chyby grafické vrstvy hlásí loader PREZENTACE (simulaci by nezajímaly):
        /// neznámý znak povrchu, špatný počet řádků, chybějící sekce.
        /// </summary>
        [Fact]
        public void InvalidSurfaceLayer_IsReportedByPresentationLoader()
        {
            var unknown = new MapTextBuilder(Small, Small) { Surface = (x, y) => x == 7 && y == 2 ? '?' : 'g' };
            AssertSurfaceError(unknown.Build(), "neznámý znak povrchu \"?\"", "[7, 2]");

            string text = new MapTextBuilder(Small, Small).Build();
            AssertSurfaceError(text.Substring(0, text.Length - Small - 1), "[visual.surface]", "127 řádků");

            AssertSurfaceError(new MapTextBuilder(Small, Small) { Surface = null }.Build(), "chybí sekce [visual.surface]");
        }

        /// <summary>Validace <c>surfaces.json</c>: duplicitní znak, cesta mimo projekt, špatná barva.</summary>
        [Fact]
        public void InvalidCatalog_IsRejected()
        {
            AssertCatalogError(root => root["surfaces"]![1]!["symbol"] = "g", "znak \"g\"");
            AssertCatalogError(root => root["surfaces"]![0]!["textures"]!["albedo"] = "C:/textury/trava.png", "albedo", "res://");
            AssertCatalogError(root => root["surfaces"]![0]!["color"] = "zelená", "color", "#RRGGBB");
            AssertCatalogError(root => root["surfaces"]![0]!["textures"]!["specular"] = "res://x.png", "specular", "neznámé pole");
        }

        /// <summary>
        /// Vymění znaky v sekci [visual.surface] funkcí <paramref name="replace"/>;
        /// zbytek souboru (herní vrstva) zůstane bajt po bajtu stejný.
        /// </summary>
        private static string ReplaceVisualLayer(string text, Func<char, char> replace)
        {
            int start = text.IndexOf(SurfaceHeader, StringComparison.Ordinal) + SurfaceHeader.Length;
            char[] tail = text.Substring(start).ToCharArray();
            for (int i = 0; i < tail.Length; i++)
            {
                if (tail[i] != '\n' && tail[i] != '\r')
                {
                    tail[i] = replace(tail[i]);
                }
            }

            return text.Substring(0, start) + new string(tail);
        }

        /// <summary>
        /// Odehraje krátký zápas: na každém startu 5 jednotek, pevně dané
        /// přesuny ke středu mapy. Vrátí hash po každém kroku.
        /// </summary>
        private static List<ulong> RunMatch(Map map)
        {
            const int UnitsPerPlayer = 5;
            const ulong Seed = 2024;
            var simulation = new Simulation(Seed, map);
            var units = new List<Entity>();
            for (int player = 0; player < map.PlayerCount; player++)
            {
                for (int i = 0; i < UnitsPerPlayer; i++)
                {
                    TileCoord start = map.StartPositions[player];
                    units.Add(simulation.World.CreateTestUnit(player, new TileCoord(start.X + i, start.Y).Center, Fix.Half));
                }
            }

            var hashes = new List<ulong> { simulation.World.ComputeHash() };
            FixVec2 center = new TileCoord(map.Width / 2, map.Height / 2).Center;
            for (int tick = 0; tick < Ticks; tick++)
            {
                var commands = new List<Command>();
                if (tick == 0)
                {
                    foreach (Entity unit in units)
                    {
                        commands.Add(new MoveCommand(unit.OwnerId, tick, unit.Id, center));
                    }
                }

                simulation.Step(commands);
                hashes.Add(simulation.World.ComputeHash());
            }

            return hashes;
        }

        private static void AssertSurfaceError(string text, params string[] fragments)
        {
            GameDataException error = Assert.Throws<GameDataException>(() => MapSurfaceLoader.Parse(text, "test.map", Catalog));
            bool found = error.Errors.Any(e => fragments.All(f => e.Contains(f, StringComparison.Ordinal)));
            Assert.True(found, "Očekávaná chyba [" + string.Join(" + ", fragments) + "] nenalezena v:\n" + error.Message);
        }

        private static void AssertCatalogError(Action<System.Text.Json.Nodes.JsonObject> edit, params string[] fragments)
        {
            using var data = new DataFixture();
            data.Edit(SurfacesFile, edit);
            GameDataException error = Assert.Throws<GameDataException>(() => SurfaceCatalog.Load(data.RootPath));
            bool found = error.Errors.Any(e => e.Contains(SurfacesFile, StringComparison.Ordinal) && fragments.All(f => e.Contains(f, StringComparison.Ordinal)));
            Assert.True(found, "Očekávaná chyba [" + string.Join(" + ", fragments) + "] nenalezena v:\n" + error.Message);
        }
    }
}
