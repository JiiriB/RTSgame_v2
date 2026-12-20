using System;
using System.Globalization;
using System.IO;
using Godot;
using Rts.Game.Logic;
using Rts.Game.View;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game
{
    /// <summary>
    /// Kořenový uzel hlavní scény (<c>scenes/Main.tscn</c>): načte zápas
    /// (<see cref="GameSession"/>), postaví zobrazení (terén, jednotky, kamera,
    /// ovládání, ladicí panel) a každý snímek posune hodiny taktu a překreslí stav.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Tok dat jde jedním směrem (CLAUDE.md, sekce 2): simulace → stav → prezentace.
    /// Uzly zobrazení stav jen čtou. Pořadí práce ve snímku určuje tento uzel
    /// explicitně (kroky simulace → mlha a budovy → jednotky → ladicí čáry), takže
    /// nezávisí na pořadí uzlů ve stromu scény.
    /// </para>
    /// <para>
    /// Parametry z příkazové řádky (za <c>--</c>), pro ladění a snímky obrazovky:
    /// <c>--map=soubor.map</c>, <c>--ticks=N</c> (přetočit N kroků), <c>--zoom=výška</c>, <c>--fog=T</c>
    /// (tým, −1 = bez mlhy), <c>--debug</c> (panel a všechny ladicí čáry),
    /// <c>--screenshot=cesta.png</c> (uložit snímek a skončit), <c>--frames=N</c>.
    /// </para>
    /// </remarks>
    public partial class Main : Node3D
    {
        /// <summary>Výchozí mapa (PROVIZORNÍ – výběr mapy přinese úkol 6.6).</summary>
        private const string DefaultMapFile = "test_2p_256.map";

        /// <summary>Seed ukázkového zápasu (PROVIZORNÍ – úkol 6.6).</summary>
        private const ulong DemoSeed = 1;

        /// <summary>Hráč u tohoto počítače (PROVIZORNÍ – úkol 6.6).</summary>
        private const int LocalPlayerId = 0;

        /// <summary>Po kolika snímcích se uloží snímek obrazovky (čas na načtení shaderů).</summary>
        private const int DefaultScreenshotFrames = 90;

        private GameSession? session;
        private TerrainView terrain = null!;
        private EntityView entities = null!;
        private RtsCamera rtsCamera = null!;
        private DebugOverlay overlay = null!;
        private DebugPanel debugPanel = null!;
        private PlayerInput playerInput = null!;

        private string? screenshotPath;
        private int screenshotFrames = DefaultScreenshotFrames;
        private int frame;

        /// <summary>Načte zápas a postaví zobrazení.</summary>
        public override void _Ready()
        {
            GD.Print($"RTS prototyp: simulace '{SimAssembly.Name}' je připojena.");
            InputActions.EnsureDefaults();

            string mapFile = DefaultMapFile;
            int fastForward = 0;
            int? fogTeam = null;
            bool debug = false;
            float? zoom = null;
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                string value = arg.Contains('=') ? arg[(arg.IndexOf('=') + 1)..] : string.Empty;
                if (arg.StartsWith("--map=", StringComparison.Ordinal))
                {
                    mapFile = value;
                }
                else if (arg.StartsWith("--ticks=", StringComparison.Ordinal))
                {
                    fastForward = int.Parse(value, CultureInfo.InvariantCulture);
                }
                else if (arg.StartsWith("--fog=", StringComparison.Ordinal))
                {
                    fogTeam = int.Parse(value, CultureInfo.InvariantCulture);
                }
                else if (arg.StartsWith("--zoom=", StringComparison.Ordinal))
                {
                    zoom = float.Parse(value, CultureInfo.InvariantCulture);
                }
                else if (arg == "--debug")
                {
                    debug = true;
                }
                else if (arg.StartsWith("--screenshot=", StringComparison.Ordinal))
                {
                    screenshotPath = value;
                }
                else if (arg.StartsWith("--frames=", StringComparison.Ordinal))
                {
                    screenshotFrames = int.Parse(value, CultureInfo.InvariantCulture);
                }
            }

            // Složka data/ vedle project.godot. (Pro exportovanou hru se bude muset
            // data přibalit – to vyřeší úkol na export.)
            string dataDirectory = ProjectSettings.GlobalizePath("res://data");
            try
            {
                session = new GameSession(dataDirectory, mapFile, DemoSeed, LocalPlayerId);
            }
            catch (Exception exception) when (exception is GameDataException || exception is IOException || exception is ArgumentException)
            {
                // Chyba v datech zastaví start (CLAUDE.md, sekce 5) – nahlas a srozumitelně.
                GD.PushError("Zápas se nepodařilo načíst: " + exception.Message);
                GetTree().Quit(1);
                return;
            }

            for (int i = 0; i < fastForward; i++)
            {
                session.RunTick();
            }

            if (fogTeam.HasValue)
            {
                session.Viewer.FogTeam = fogTeam.Value;
            }

            var cameraSettings = new CameraSettings();
            if (zoom.HasValue)
            {
                cameraSettings = new CameraSettings { StartHeight = zoom.Value, MaxHeight = Math.Max(cameraSettings.MaxHeight, zoom.Value) };
            }

            BuildScene(session, cameraSettings);
            if (debug)
            {
                debugPanel.ShowAll();
            }

            RefreshFogAndStatic();
        }

        /// <summary>Posune takt, překreslí stav; případně uloží snímek obrazovky.</summary>
        public override void _Process(double delta)
        {
            if (session == null)
            {
                return;
            }

            if (session.Update(delta) > 0)
            {
                // Mlha, budovy a ložiska se mění jen krokem simulace – ne každý snímek.
                RefreshFogAndStatic();
                playerInput.AfterTick();
            }

            entities.UpdateUnits(session, playerInput.Selection);
            overlay.Redraw(session, rtsCamera.Focus);

            frame++;
            if (screenshotPath != null && frame == screenshotFrames)
            {
                SaveScreenshot(screenshotPath);
                GetTree().Quit();
            }
        }

        /// <summary>Postaví uzly zobrazení (světlo, terén, objekty, ladění, kamera).</summary>
        private void BuildScene(GameSession game, CameraSettings cameraSettings)
        {
            AddEnvironment();

            terrain = new TerrainView { Name = "Terrain" };
            AddChild(terrain);
            terrain.Build(game.Map, game.Surfaces);

            entities = new EntityView { Name = "Entities" };
            AddChild(entities);
            entities.Build(game.Data.Movement);

            overlay = new DebugOverlay { Name = "DebugOverlay" };
            AddChild(overlay);

            TileCoord start = game.Map.StartPositions[game.Viewer.LocalPlayerId];
            rtsCamera = new RtsCamera { Name = "Camera" };
            AddChild(rtsCamera);
            rtsCamera.Setup(cameraSettings, game.Map.Width, game.Map.Height, new Vector2(start.X + 0.5f, start.Y + 0.5f));

            var feedback = new InputFeedback { Name = "InputFeedback" };
            AddChild(feedback);
            playerInput = new PlayerInput { Name = "PlayerInput", Session = game, Camera = rtsCamera, Entities = entities, Feedback = feedback };
            AddChild(playerInput);

            debugPanel = new DebugPanel { Name = "DebugPanel", Session = game, Overlay = overlay, Entities = entities };
            debugPanel.FogTeamChanged += team =>
            {
                game.Viewer.FogTeam = team;
                RefreshFogAndStatic();
            };
            AddChild(debugPanel);
        }

        /// <summary>Přepočítá mlhu a budovy / ložiska z pohledu aktuálního týmu.</summary>
        private void RefreshFogAndStatic()
        {
            if (session == null)
            {
                return;
            }

            terrain.UpdateFog(session.World, session.Viewer.FogTeam);
            entities.RebuildStatic(session, terrain.FogBytes);
        }

        /// <summary>Slunce a okolní světlo (zástupné nastavení).</summary>
        private void AddEnvironment()
        {
            var environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.05f, 0.05f, 0.07f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.75f, 0.8f, 0.9f),
                AmbientLightEnergy = 0.45f,
            };
            AddChild(new WorldEnvironment { Environment = environment });

            // Slunce shora z jihovýchodu – stíny padají od kamery, tvary jsou čitelné.
            AddChild(new DirectionalLight3D
            {
                Name = "Sun",
                RotationDegrees = new Vector3(-55f, 30f, 0f),
                LightEnergy = 1.1f,
                ShadowEnabled = true,
            });
        }

        /// <summary>Uloží obsah okna do PNG (jen s oknem – bez okna obraz neexistuje).</summary>
        private void SaveScreenshot(string path)
        {
            if (DisplayServer.GetName() == "headless")
            {
                GD.Print("Snímek obrazovky bez okna nejde uložit (--headless).");
                return;
            }

            Error error = GetViewport().GetTexture().GetImage().SavePng(path);
            GD.Print(error == Error.Ok ? "Snímek uložen: " + path : "Snímek se nepodařilo uložit: " + error);
        }
    }
}
