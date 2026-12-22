using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Godot;
using Rts.Game.Logic;

namespace Rts.Game.View
{
    /// <summary>
    /// Kontrola HUD ve skutečném okně (<c>--hud-check</c>): projde velikosti okna a všechny
    /// druhy obsahu panelu výběru (<see cref="HudSamples"/>) a změří skutečné obdélníky.
    /// </summary>
    /// <remarks>
    /// Testy bez Godotu ověří výpočet rozložení (<see cref="HudLayout"/>), ale nevědí, jak
    /// velký je text vykreslený písmem Godotu. To zjistí jen běžící hra – proto tahle
    /// kontrola: panel má vždy stejnou velikost, obsah se do něj vejde a části se nepřekrývají.
    /// </remarks>
    public partial class HudCheck : Node
    {
        /// <summary>Zkoušené velikosti okna (nejmenší povolená až 1440p).</summary>
        private static readonly Vector2I[] Sizes =
        {
            new Vector2I(HudLayout.MinScreenWidth, HudLayout.MinScreenHeight),
            new Vector2I(1280, 720),
            new Vector2I(1600, 900),
            new Vector2I(1920, 1080),
            new Vector2I(2560, 1440),
        };

        /// <summary>Kolik snímků počkat, než Godot přepočítá rozložení prvků.</summary>
        private const int SettleFrames = 3;

        /// <summary>HUD, který se kontroluje.</summary>
        public Hud Hud { get; set; } = null!;

        /// <summary>Nápověda (kreslí ji ovládání).</summary>
        public InputFeedback Feedback { get; set; } = null!;

        /// <summary>Ladicí panel.</summary>
        public DebugPanel Debug { get; set; } = null!;

        /// <summary>Spustí kontrolu; po ní hru ukončí (kód 1 = nalezen problém).</summary>
        public override async void _Ready()
        {
            // Bez čekání na obnovovací frekvenci monitoru proběhnou stovky snímků rychleji.
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            int problems = 0;
            foreach (Vector2I size in Sizes)
            {
                // Vykreslovací plocha se nastaví přímo: okno může systém omezit na velikost monitoru.
                Window window = GetWindow();
                window.ContentScaleSize = size;
                window.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
                window.ContentScaleAspect = Window.ContentScaleAspectEnum.Ignore;
                Debug.Visible = true;
                problems += await CheckSize(size);
            }

            problems += CheckMinimapClicks();
            MeasureMinimap();
            GD.Print(problems == 0 ? "Kontrola HUD: v pořádku." : "Kontrola HUD: problémů " + problems.ToString(CultureInfo.InvariantCulture));
            GetTree().Quit(problems == 0 ? 0 : 1);
        }

        /// <summary>Zkontroluje všechny obsahy panelu při jedné velikosti okna.</summary>
        private async Task<int> CheckSize(Vector2I size)
        {
            int problems = 0;
            Vector2 largest = Vector2.Zero;
            Rect2? firstPanel = null;
            GameSession session = Hud.Session;
            foreach ((string name, SelectionPanelContent content) in HudSamples.All(session.Data, session.Viewer.LocalPlayerId, session.World.ProductionQueueLimit, session.World.PopulationLimit))
            {
                Hud.ShowSample(content);
                Feedback.SetHint("Stavba: Kasárna nemrtvých – levé tlačítko = postavit, pravé tlačítko / Esc = zrušit\nStavbu nelze zadat: ukázka důvodu");
                for (int i = 0; i < SettleFrames; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }

                Vector2 needed = Hud.SelectionPanel.ContentSize;
                Vector2 room = Hud.SelectionPanel.ContentRoom;
                largest = largest.Max(needed);
                if (needed.X > room.X || needed.Y > room.Y)
                {
                    problems += Report(size, name + ": obsah " + needed + " se nevejde do " + room);
                }

                var parts = new List<(string Name, Rect2 Rect)>(Hud.Parts())
                {
                    ("nápověda", Feedback.HintRect),
                    ("ladicí panel", Debug.PanelRect),
                };
                Rect2 panel = Hud.SelectionPanel.GetGlobalRect();
                firstPanel ??= panel;
                if (panel != firstPanel.Value)
                {
                    problems += Report(size, name + ": panel " + panel + " se liší od " + firstPanel.Value);
                }

                for (int a = 0; a < parts.Count; a++)
                {
                    if (!new Rect2(Vector2.Zero, size).Encloses(parts[a].Rect))
                    {
                        problems += Report(size, name + ": " + parts[a].Name + " " + parts[a].Rect + " je mimo obrazovku");
                    }

                    for (int b = a + 1; b < parts.Count; b++)
                    {
                        if (parts[a].Rect.Intersects(parts[b].Rect))
                        {
                            problems += Report(size, name + ": " + parts[a].Name + " " + parts[a].Rect + " × " + parts[b].Name + " " + parts[b].Rect);
                        }
                    }
                }
            }

            GD.Print("HUD " + size + ": panel " + firstPanel + ", největší obsah " + largest + " z " + Hud.SelectionPanel.ContentRoom);
            return problems;
        }

        /// <summary>Vypíše průměrnou cenu překreslení minimapy (závisí na velikosti mapy).</summary>
        private void MeasureMinimap()
        {
            const int Repeats = 50;
            ulong started = Time.GetTicksUsec();
            for (int i = 0; i < Repeats; i++)
            {
                Hud.Minimap.RefreshImage();
            }

            double milliseconds = (Time.GetTicksUsec() - started) / 1000.0 / Repeats;
            GD.Print("Minimapa: překreslení " + milliseconds.ToString("0.00", CultureInfo.InvariantCulture) + " ms");
        }

        /// <summary>
        /// Podstrčí Godotu kliknutí na minimapu (celá cesta událostí, ne jen výpočet):
        /// levé musí přesunout kameru, pravé zařadit příkaz vybrané jednotce,
        /// A + levé útok za pohybu bez pohybu kamery.
        /// </summary>
        private int CheckMinimapClicks()
        {
            int problems = 0;
            GameSession session = Hud.Session;
            Rect2 rect = default;
            foreach ((string name, Rect2 part) in Hud.Parts())
            {
                rect = name == "minimapa" ? part : rect;
            }

            var size = new Vector2I((int)GetViewport().GetVisibleRect().Size.X, (int)GetViewport().GetVisibleRect().Size.Y);
            Click(rect.GetCenter(), MouseButton.Left);
            var center = new Vector2(session.Map.Width / 2f, session.Map.Height / 2f);
            if (Hud.Camera.Focus.DistanceTo(center) > session.Map.Width / rect.Size.X * 2f)
            {
                problems += Report(size, "levé tlačítko na střed minimapy: kamera je na " + Hud.Camera.Focus);
            }

            foreach (Rts.Sim.GameWorld.Entity unit in session.World.Entities)
            {
                if (unit.OwnerId == session.Viewer.LocalPlayerId)
                {
                    Hud.Selection.SetUnits(new[] { unit.Id });
                    break;
                }
            }

            int before = session.Scheduler.PendingCount;
            Click(rect.GetCenter(), MouseButton.Right);
            if (session.Scheduler.PendingCount != before + 1)
            {
                problems += Report(size, "pravé tlačítko na minimapu nezadalo příkaz");
            }

            using (var key = new InputEventAction { Action = InputActions.AttackMove, Pressed = true })
            {
                GetViewport().PushInput(key, true);
            }

            Vector2 focus = Hud.Camera.Focus;
            Click(rect.Position + (rect.Size / 4f), MouseButton.Left);
            List<Rts.Sim.Commands.Command> commands = session.Scheduler.TakeFor(session.CommandTick);
            if (commands.Count == 0 || commands[^1] is not Rts.Sim.Commands.AttackMoveCommand || Hud.Camera.Focus != focus)
            {
                problems += Report(size, "A + levé tlačítko na minimapu nezadalo útok za pohybu, nebo pohnulo kamerou");
            }

            // Režim po zadání skončil: další levé tlačítko už zase hýbe kamerou.
            Click(rect.Position + (rect.Size / 4f), MouseButton.Left);
            if (Hud.Camera.Focus == focus)
            {
                problems += Report(size, "po útoku za pohybu levé tlačítko nehýbe kamerou");
            }

            return problems;
        }

        /// <summary>Stisk a puštění tlačítka v bodě obrazovky (Godot je zpracuje ihned, ještě před dalším krokem simulace).</summary>
        private void Click(Vector2 position, MouseButton button)
        {
            foreach (bool pressed in new[] { true, false })
            {
                // using: Godot při ukončení spadne, když C# drží neuvolněnou událost.
                using var click = new InputEventMouseButton { ButtonIndex = button, Pressed = pressed, Position = position, GlobalPosition = position };
                GetViewport().PushInput(click, true);
            }
        }

        private static int Report(Vector2I size, string text)
        {
            GD.Print("PROBLÉM HUD " + size + " – " + text);
            return 1;
        }
    }
}
