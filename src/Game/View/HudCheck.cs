using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Godot;
using Rts.Game.Logic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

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

        /// <summary>Ovládání (kontrola režimů).</summary>
        public PlayerInput PlayerInput { get; set; } = null!;

        /// <summary>Zobrazení bodu shromáždění.</summary>
        public RallyView Rally { get; set; } = null!;

        /// <summary>Cesta z <c>--screenshot</c>: kontrola uloží snímky „cesta-název.png“; null = žádné.</summary>
        public string? ShotPrefix { get; set; }

        /// <summary>Velikost plochy při zkoušení ovládání a snímcích.</summary>
        private static readonly Vector2I ActionSize = new Vector2I(1600, 900);

        /// <summary>Jak dlouho (s) čekat na projev příkazu v simulaci.</summary>
        private const double EffectTimeout = 6;

        /// <summary>Totéž pro stavbu: stavitel na místo nejdřív dojde.</summary>
        private const double WalkTimeout = 20;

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
            GetWindow().ContentScaleSize = ActionSize;
            Hud.EndSamples();
            Feedback.SetHint(string.Empty);
            problems += await CheckActions();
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

        /// <summary>
        /// Doplňky 6.4 skutečnými kliknutími: ladicí tlačítka, Shift + klik, nabídka staveb,
        /// bod shromáždění a schopnost (jen když ji nějaká jednotka v datech má).
        /// </summary>
        private async Task<int> CheckActions()
        {
            int problems = 0;
            GameSession session = Hud.Session;
            World world = session.World;
            int me = session.Viewer.LocalPlayerId;
            int foe = me == 0 ? 1 : 0;
            Building home = Find(world.Buildings, building => building.OwnerId == me)!;
            var homeCenter = new Vector2(home.Origin.X + (home.Width / 2f), home.Origin.Y + (home.Height / 2f));

            // Ladicí příkazy.
            Hud.Camera.SetFocus(homeCenter + new Vector2(0, 7));
            await Frames();
            int stock = world.GetResources(me).Amounts[0];
            ClickNode(Debug, "DebugResources");
            problems += await Expect("ladicí suroviny", () => world.GetResources(me).Amounts[0] >= stock + 1000);
            Choose("DebugLimit", 0);
            problems += await Expect("ladicí limit populace", () => world.PopulationLimit == 10);
            ClickNode(Debug, "DebugNotify");
            ClickNode(Debug, "DebugNotify");
            ClickNode(Debug, "DebugNotify");
            int units = world.Entities.Count;
            Choose("DebugOwner", foe);
            Choose("DebugUnit", IndexOfUnit(session.Data, type => type.Role == UnitRole.Builder && type.Race == world.GetRace(foe)));
            ClickNode(Debug, "DebugCreate");
            problems += await Expect("ladicí jednotka", () => world.Entities.Count > units);
            Entity enemy = world.Entities[^1];
            await Shot("ladeni");

            // Shift + klik v mřížce.
            var mine = new List<EntityId>();
            Entity? builder = null;
            foreach (Entity unit in world.Entities)
            {
                if (unit.OwnerId == me)
                {
                    mine.Add(unit.Id);
                    builder ??= unit.Constructor != null ? unit : null;
                }
            }

            Hud.Selection.SetUnits(mine);
            await Frames();
            await Shot("mrizka");
            Input.ActionPress(InputActions.SelectionAdd);
            ClickNode(Hud.SelectionPanel, "Unit0");
            Input.ActionRelease(InputActions.SelectionAdd);
            problems += Check("Shift + klik v mřížce", Hud.Selection.Units.Count == mine.Count - 1 && !Contains(Hud.Selection.Units, mine[0]));

            // Nabídka staveb: klik na tlačítko, pak na volné místo.
            Hud.Selection.SetUnits(new[] { builder!.Id });
            await Frames();
            ClickNode(Hud.SelectionPanel, "Build1");
            BuildingDef? placed = PlayerInput.PlacedBuilding;
            problems += Check("nabídka staveb", placed != null && placed.Id == builder.Constructor!.CanBuild[1]);
            if (placed != null)
            {
                await Shot("stavba");
                TileCoord? spot = FindSpot(session, placed, home);
                problems += Check("místo stavby", spot != null);
                if (spot != null)
                {
                    int buildings = world.Buildings.Count;
                    Click(ToScreen(spot.Value.X + (placed.Width / 2f), spot.Value.Y + (placed.Height / 2f)), MouseButton.Left);
                    problems += Check("konec režimu stavby", PlayerInput.PlacedBuilding == null);
                    problems += await Expect("zahájení stavby", () => world.Buildings.Count > buildings, WalkTimeout);
                }
            }

            // Bod shromáždění: země, ložisko, nepřítel, spřátelená jednotka.
            Hud.Selection.SetSingle(home.Id, SelectionKind.OwnBuilding);
            var ground = new TileCoord(home.Origin.X + 8, home.Origin.Y + 8);
            session.Issue(new SetRallyPointCommand(me, session.CommandTick, home.Id, ground.Center));
            problems += await ExpectRally(RallyKind.Ground, "zem");
            session.Issue(new SetRallyPointCommand(me, session.CommandTick, home.Id, NearestDeposit(world, home)));
            problems += await ExpectRally(RallyKind.Deposit, "lozisko");
            session.Issue(SetRallyPointCommand.OnObject(me, session.CommandTick, home.Id, builder.Id));
            problems += await ExpectRally(RallyKind.Friendly, "spojenec");
            if (!world.TryGetEntity(enemy.Id, out _))
            {
                // Armáda ukázkového zápasu ho mezitím mohla zabít.
                ClickNode(Debug, "DebugCreate");
                int count = world.Entities.Count;
                await Expect("nový nepřítel", () => world.Entities.Count > count);
                enemy = world.Entities[^1];
            }

            session.Issue(SetRallyPointCommand.OnObject(me, session.CommandTick, home.Id, enemy.Id));
            problems += await ExpectRally(RallyKind.Enemy, "nepritel");

            return problems + await CheckAbility(session, me);
        }

        /// <summary>Klávesa i ikona zapnou cílení, klik na nepřítele schopnost sešle.</summary>
        private async Task<int> CheckAbility(GameSession session, int me)
        {
            World world = session.World;
            Entity? caster = Find(world.Entities, unit => unit.OwnerId == me && AbilityTool.InSlot(unit.UnitType!, 0) != null);
            if (caster == null)
            {
                GD.Print("Schopnosti: v těchto datech je žádná jednotka nemá – přeskočeno (použij --data=).");
                return 0;
            }

            int index = caster.UnitType!.IndexOfAbility(AbilityTool.InSlot(caster.UnitType, 0)!.Id);
            Hud.Selection.SetUnits(new[] { caster.Id });
            Hud.Camera.SetFocus(new Vector2(PositionInterpolator.ToFloat(caster.Position.X) + 3, PositionInterpolator.ToFloat(caster.Position.Y)));
            await Frames();
            int problems = 0;
            using (var key = new InputEventAction { Action = InputActions.Ability(0), Pressed = true })
            {
                GetViewport().PushInput(key, true);
            }

            problems += Check("klávesa Q", PlayerInput.IsAbilityMode);
            using (var cancel = new InputEventAction { Action = InputActions.Cancel, Pressed = true })
            {
                GetViewport().PushInput(cancel, true);
            }

            problems += Check("Esc ruší cílení", !PlayerInput.IsAbilityMode);

            int count = world.Entities.Count;
            ClickNode(Debug, "DebugCreate");
            problems += await Expect("cíl schopnosti", () => world.Entities.Count > count);
            Entity target = world.Entities[^1];
            ClickNode(Hud.SelectionPanel, "Ability" + index.ToString(CultureInfo.InvariantCulture));
            problems += Check("klik na ikonu schopnosti", PlayerInput.IsAbilityMode);
            await Shot("cileni");
            Click(ToScreen(PositionInterpolator.ToFloat(target.Position.X), PositionInterpolator.ToFloat(target.Position.Y)), MouseButton.Left);
            problems += Check("konec cílení", !PlayerInput.IsAbilityMode);
            problems += await Expect("seslání schopnosti", () => caster.Combatant!.AbilityCooldowns[index] > 0);
            await Shot("cooldown");
            return problems;
        }

        private async Task<int> ExpectRally(RallyKind kind, string shot)
        {
            int problems = await Expect("bod shromáždění " + kind, () => Rally.Shown?.Kind == kind);
            await Shot("bod-" + shot);
            return problems;
        }

        private async Task Frames()
        {
            for (int i = 0; i < SettleFrames; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }

        /// <summary>Čeká, až se příkaz projeví (vykoná se až se zpožděním v simulaci).</summary>
        private async Task<int> Expect(string what, System.Func<bool> condition, double timeout = EffectTimeout)
        {
            ulong end = Time.GetTicksMsec() + (ulong)(timeout * 1000);
            while (!condition() && Time.GetTicksMsec() < end)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }

            return Check(what, condition());
        }

        private static int Check(string what, bool ok)
        {
            GD.Print((ok ? "OK " : "PROBLÉM ") + what);
            return ok ? 0 : 1;
        }

        private async Task Shot(string name)
        {
            if (ShotPrefix != null)
            {
                await Frames();
                await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
                using Image image = GetViewport().GetTexture().GetImage();
                image.SavePng(ShotPrefix + "-" + name + ".png");
            }
        }

        private void ClickNode(Node root, string name)
        {
            if (root.FindChild(name, true, false) is Control control)
            {
                Click(control.GetGlobalRect().GetCenter(), MouseButton.Left);
            }
            else
            {
                GD.Print("PROBLÉM: prvek " + name + " neexistuje.");
            }
        }

        /// <summary>Zvolí položku nabídky (rozbalovací okno Godotu nejde podstrčeným klikem spolehlivě ovládat).</summary>
        private void Choose(string name, int index)
        {
            var option = (OptionButton)Debug.FindChild(name, true, false);
            option.Select(index);
            option.EmitSignal(OptionButton.SignalName.ItemSelected, index);
        }

        private Vector2 ToScreen(float x, float z) => Hud.Camera.Camera.UnprojectPosition(new Vector3(x, Hud.Session.Heights.SurfaceAt(x, z), z));

        /// <summary>Volné místo pro stavbu, které je vidět mezi částmi HUD.</summary>
        private TileCoord? FindSpot(GameSession session, BuildingDef type, Building home)
        {
            for (int y = home.Origin.Y - 6; y < home.Origin.Y + 14; y++)
            {
                for (int x = home.Origin.X - 14; x < home.Origin.X + 14; x++)
                {
                    var origin = new TileCoord(x, y);
                    OrderResolver.Build(session.World, session.Viewer.LocalPlayerId, session.CommandTick, Hud.Selection, type, origin, out BuildProblem problem);
                    Vector2 screen = ToScreen(x + (type.Width / 2f), y + (type.Height / 2f));
                    bool covered = Debug.PanelRect.HasPoint(screen) || !new Rect2(Vector2.Zero, ActionSize).HasPoint(screen);
                    foreach ((string _, Rect2 rect) in Hud.Parts())
                    {
                        covered |= rect.HasPoint(screen);
                    }

                    if (problem == BuildProblem.None && !covered)
                    {
                        return origin;
                    }
                }
            }

            return null;
        }

        private static EntityId NearestDeposit(World world, Building home)
        {
            ResourceDeposit best = world.Deposits[0];
            foreach (ResourceDeposit deposit in world.Deposits)
            {
                if (Distance(deposit) < Distance(best))
                {
                    best = deposit;
                }
            }

            return best.Id;

            int Distance(ResourceDeposit deposit) => System.Math.Abs(deposit.Origin.X - home.Origin.X) + System.Math.Abs(deposit.Origin.Y - home.Origin.Y);
        }

        private static int IndexOfUnit(GameData data, System.Func<UnitDef, bool> match)
        {
            for (int i = 0; i < data.Units.Count; i++)
            {
                if (match(data.Units[i]))
                {
                    return i;
                }
            }

            return 0;
        }

        private static T? Find<T>(IReadOnlyList<T> items, System.Func<T, bool> match)
            where T : class
        {
            foreach (T item in items)
            {
                if (match(item))
                {
                    return item;
                }
            }

            return null;
        }

        private static bool Contains(IReadOnlyList<EntityId> ids, EntityId id)
        {
            foreach (EntityId item in ids)
            {
                if (item == id)
                {
                    return true;
                }
            }

            return false;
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
