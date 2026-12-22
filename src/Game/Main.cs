using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Godot;
using Rts.Game.Logic;
using Rts.Game.View;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game
{
	/// <summary>
	/// Kořenový uzel hlavní scény (<c>scenes/Main.tscn</c>): načte zápas
	/// (<see cref="GameSession"/>), postaví zobrazení (terén, jednotky, kamera,
	/// ovládání, ladicí panel, HUD) a každý snímek posune hodiny taktu a překreslí stav.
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
	/// (tým, −1 = bez mlhy), <c>--focus=x,z</c> (bod pohledu kamery), <c>--debug</c> (panel a všechny ladicí čáry),
	/// <c>--screenshot=cesta.png</c> (uložit snímek a skončit), <c>--frames=N</c>,
	/// <c>--select=unit|units|building</c> (ladicí výběr pro snímek HUD),
	/// <c>--data=složka</c> (jiná herní data, např. s testovací schopností),
	/// <c>--hud-check</c> (změří části HUD při různých velikostech okna a skončí, <see cref="HudCheck"/>).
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
		private Hud hud = null!;
		private InputFeedback feedback = null!;
		private RallyView rally = null!;

		private string? screenshotPath;
		private string? selectOnStart;
		private int screenshotFrames = DefaultScreenshotFrames;
		private bool hudCheck;
		private int frame;

		/// <summary>Načte zápas a postaví zobrazení.</summary>
		public override void _Ready()
		{
			GD.Print($"RTS prototyp: simulace '{SimAssembly.Name}' je připojena.");
			InputActions.EnsureDefaults();

			string mapFile = DefaultMapFile;

			// Složka data/ vedle project.godot. (Pro exportovanou hru se bude muset
			// data přibalit – to vyřeší úkol na export.)
			string dataDirectory = ProjectSettings.GlobalizePath("res://data");
			int fastForward = 0;
			int? fogTeam = null;
			bool debug = false;
			float? zoom = null;
			Vector2? focus = null;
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
				else if (arg.StartsWith("--data=", StringComparison.Ordinal))
				{
					dataDirectory = value;
				}
				else if (arg.StartsWith("--focus=", StringComparison.Ordinal))
				{
					string[] parts = value.Split(',');
					focus = new Vector2(float.Parse(parts[0], CultureInfo.InvariantCulture), float.Parse(parts[1], CultureInfo.InvariantCulture));
				}
				else if (arg == "--hud-check")
				{
					hudCheck = true;
				}
				else if (arg == "--debug")
				{
					debug = true;
				}
				else if (arg.StartsWith("--screenshot=", StringComparison.Ordinal))
				{
					screenshotPath = value;
				}
				else if (arg.StartsWith("--select=", StringComparison.Ordinal))
				{
					selectOnStart = value;
				}
				else if (arg.StartsWith("--frames=", StringComparison.Ordinal))
				{
					screenshotFrames = int.Parse(value, CultureInfo.InvariantCulture);
				}
			}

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

			foreach (MapWarning warning in session.MapWarnings)
			{
				GD.PushWarning("Mapa " + mapFile + ": " + warning.Message);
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
			if (focus.HasValue)
			{
				rtsCamera.SetFocus(focus.Value);
			}

			if (debug)
			{
				debugPanel.ShowAll();
			}

			RefreshFogAndStatic();
			if (selectOnStart != null)
			{
				SelectOnStart(session, selectOnStart);
			}

			if (hudCheck)
			{
				AddChild(new HudCheck { Name = "HudCheck", Hud = hud, Feedback = feedback, Debug = debugPanel, PlayerInput = playerInput, Rally = rally, ShotPrefix = screenshotPath?.Replace(".png", string.Empty, StringComparison.OrdinalIgnoreCase) });
			}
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
				hud.RefreshResources();
			}

			entities.UpdateUnits(session, playerInput.Selection);
			rally.Redraw(session, playerInput.Selection);
			overlay.Redraw(session, rtsCamera.Focus);

			frame++;
			if (screenshotPath != null && !hudCheck && frame == screenshotFrames)
			{
				SaveScreenshot(screenshotPath);
				GetTree().Quit();
			}
		}

		/// <summary>Postaví uzly zobrazení (světlo, terén, objekty, ladění, kamera).</summary>
		private void BuildScene(GameSession game, CameraSettings cameraSettings)
		{
			// Menší okno by HUD nepojalo (HudLayout) – nedovolíme ho.
			GetWindow().MinSize = new Vector2I(HudLayout.MinScreenWidth, HudLayout.MinScreenHeight);
			AddEnvironment();

			terrain = new TerrainView { Name = "Terrain" };
			AddChild(terrain);
			terrain.Build(game.Map, game.Surfaces, game.Heights);

			entities = new EntityView { Name = "Entities" };
			AddChild(entities);
			entities.Build(game.Heights);

			// Bod shromáždění vybrané budovy (6.4).
			rally = new RallyView { Name = "Rally" };
			AddChild(rally);

			overlay = new DebugOverlay { Name = "DebugOverlay" };
			AddChild(overlay);

			TileCoord start = game.Map.StartPositions[game.Viewer.LocalPlayerId];
			rtsCamera = new RtsCamera { Name = "Camera" };
			AddChild(rtsCamera);
			rtsCamera.Setup(cameraSettings, game.Map.Width, game.Map.Height, game.Heights, new Vector2(start.X + 0.5f, start.Y + 0.5f));

			feedback = new InputFeedback { Name = "InputFeedback" };
			AddChild(feedback);
			playerInput = new PlayerInput { Name = "PlayerInput", Session = game, Camera = rtsCamera, Entities = entities, Feedback = feedback };
			AddChild(playerInput);

			debugPanel = new DebugPanel { Name = "DebugPanel", Session = game, Overlay = overlay, Entities = entities, Camera = rtsCamera };
			debugPanel.FogTeamChanged += team =>
			{
				game.Viewer.FogTeam = team;
				RefreshFogAndStatic();
			};
			AddChild(debugPanel);

			// HUD (úkol 6.3): lišta surovin a hlášky; klik na hlášku „Stavitel nemá co
			// těžit“ vybere stavitele přes ovládání (výběr je lokální, ne stav simulace).
			// Minimapa (6.5): klik levým hýbe kamerou, pravým zadá příkaz přes ovládání.
			hud = new Hud { Name = "Hud", Session = game, Selection = playerInput.Selection, Camera = rtsCamera, Terrain = terrain, Entities = entities, IsAttackMoveMode = () => playerInput.IsAttackMoveMode };
			hud.UnitRemoveRequested += id => playerInput.RemoveUnit(id);
			hud.BuildRequested += id => playerInput.StartBuild(id);
			hud.AbilityRequested += slot => playerInput.StartAbility(slot);
			hud.MinimapAttackMove += point => playerInput.AttackMoveAtMapPoint(point);
			hud.MinimapCommand += point => playerInput.CommandAtMapPoint(point);
			hud.UnitsRequested += units => playerInput.SelectUnits(units);
			AddChild(hud);
		}

		/// <summary>
		/// Ladicí výběr po startu (<c>--select=</c>, pro snímky HUD 6.4): <c>unit</c> = první
		/// vlastní bojová jednotka, <c>units</c> = všechny vlastní jednotky, <c>building</c> =
		/// první vlastní budova. Výběr je lokální – simulaci nemění.
		/// </summary>
		private void SelectOnStart(GameSession game, string what)
		{
			int player = game.Viewer.LocalPlayerId;
			var own = new List<EntityId>();
			foreach (Entity entity in game.World.Entities)
			{
				if (entity.OwnerId == player)
				{
					own.Add(entity.Id);
				}
			}

			switch (what)
			{
				case "unit":
					foreach (Entity entity in game.World.Entities)
					{
						if (entity.OwnerId == player && entity.UnitType != null && entity.UnitType.Role != UnitRole.Builder)
						{
							playerInput.SelectUnits(new[] { entity.Id });
							return;
						}
					}

					break;
				case "units":
					playerInput.SelectUnits(own);
					break;
				case "building":
					foreach (Building building in game.World.Buildings)
					{
						if (building.OwnerId == player)
						{
							playerInput.Selection.SetSingle(building.Id, SelectionKind.OwnBuilding);
							return;
						}
					}

					break;
				default:
					GD.PushWarning("Neznámá hodnota --select=" + what + " (unit / units / building).");
					break;
			}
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
