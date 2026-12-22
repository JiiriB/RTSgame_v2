using System;
using System.Globalization;
using Godot;
using Rts.Game.Logic;
using Rts.Sim.Commands;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.View
{
    /// <summary>
    /// Ladicí panel (F3, úkol 6.1): číslo kroku, hash stavu, délka kroku simulace
    /// (průměr / maximum), FPS, počet jednotek; přepínače ladicích čar a mlhy
    /// z pohledu libovolného týmu. Stav čte; ladicí příkazy (suroviny, jednotka, hláška,
    /// limit populace – doplněk 6.4) posílá jako Commandy.
    /// </summary>
    /// <remarks>
    /// V hotové hře půjde vypnout (<see cref="Enabled"/>) – mlha „z pohledu jiného
    /// týmu“ by jinak byla podvod. Volby panelu nejsou ve stavu simulace.
    /// </remarks>
    public partial class DebugPanel : CanvasLayer
    {
        /// <summary>Jak často se přepisuje text (s) – každý snímek by byl nečitelný a zbytečně drahý.</summary>
        private const double TextRefreshSeconds = 0.25;

        /// <summary>Počet sloupců přepínačů (panel se musí vejít nad nápovědu, viz <see cref="HudLayout"/>).</summary>
        private const int ToggleColumns = 2;

        /// <summary>Kolik od každé suroviny přidá tlačítko.</summary>
        private const int ResourceGrant = 1000;

        /// <summary>Nabízené limity populace (nízké = jde hned vidět žlutou a červenou).</summary>
        private static readonly int[] PopulationLimits = { 10, 30, 50, 200, 1000 };

        private int nextNotification;
        private PanelContainer panel = null!;
        private Label stats = null!;
        private OptionButton fogOption = null!;
        private CheckBox[] toggles = System.Array.Empty<CheckBox>();
        private double sinceRefresh = TextRefreshSeconds;

        /// <summary>Smí se panel otevřít? (V hotové hře false.)</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Relace, ze které panel čte.</summary>
        public GameSession Session { get; set; } = null!;

        /// <summary>Ladicí čáry, které panel zapíná.</summary>
        public DebugOverlay Overlay { get; set; } = null!;

        /// <summary>Kreslení jednotek (počet nakreslených).</summary>
        public EntityView Entities { get; set; } = null!;

        /// <summary>Kamera – nová jednotka vznikne v místě pohledu.</summary>
        public RtsCamera Camera { get; set; } = null!;

        /// <summary>Skutečný obdélník panelu (kontrola HUD).</summary>
        public Rect2 PanelRect => panel.GetGlobalRect();

        /// <summary>Volá se, když uživatel přepne mlhu (číslo týmu nebo <see cref="ViewerPerspective.NoFog"/>).</summary>
        public event Action<int>? FogTeamChanged;

        /// <summary>Postaví ovládací prvky panelu.</summary>
        public override void _Ready()
        {
            panel = new PanelContainer();
            var box = new VBoxContainer();
            panel.AddChild(box);
            AddChild(panel);

            stats = new Label();
            box.AddChild(stats);
            var toggleGrid = new GridContainer { Columns = ToggleColumns };
            box.AddChild(toggleGrid);
            toggles = new[]
            {
                CreateToggle("Cesty jednotek", on => Overlay.ShowPaths = on),
                CreateToggle("Flow field", on => Overlay.ShowFlowField = on),
                CreateToggle("Cílová místa", on => Overlay.ShowSlots = on),
                CreateToggle("Prostorová mřížka", on => Overlay.ShowSpatialGrid = on),
            };
            foreach (CheckBox toggle in toggles)
            {
                toggleGrid.AddChild(toggle);
            }

            var fogRow = new HBoxContainer();
            fogRow.AddChild(new Label { Text = "Mlha:" });
            // Položka i = tým i − 1 (položka 0 = bez mlhy). Id položek nepoužíváme:
            // Godot bere id −1 jako „přiřaď automaticky“, takže NoFog by jako id nefungovalo.
            fogOption = new OptionButton { FocusMode = Control.FocusModeEnum.None };
            fogOption.AddItem("bez mlhy");
            for (int team = 0; team < FogOfWar.TeamCount; team++)
            {
                fogOption.AddItem("tým " + team.ToString(CultureInfo.InvariantCulture));
            }

            fogOption.Select(Session.Viewer.FogTeam - ViewerPerspective.NoFog);
            fogOption.ItemSelected += index => FogTeamChanged?.Invoke((int)index + ViewerPerspective.NoFog);
            fogRow.AddChild(fogOption);
            box.AddChild(fogRow);
            if (Session.World.DebugCommandsAllowed)
            {
                AddCommandRows(box);
            }

            Visible = false;
            GetViewport().SizeChanged += PlacePanel;
            PlacePanel();
        }

        /// <summary>Odhlásí se od okna.</summary>
        public override void _ExitTree() => GetViewport().SizeChanged -= PlacePanel;

        /// <summary>Vpravo nahoře pod lištou surovin; výška podle obsahu.</summary>
        private void PlacePanel()
        {
            Vector2 size = GetViewport().GetVisibleRect().Size;
            HudRect rect = HudLayout.For(size.X, size.Y).DebugPanel;
            HudStyle.Place(panel, new HudRect(rect.X, rect.Y, rect.Width, 0));
        }

        /// <summary>
        /// Ladicí příkazy. Vše jde přes <see cref="GameSession.Issue(Command)"/> – stejnou
        /// cestou a se stejným zpožděním jako rozkazy hráče.
        /// </summary>
        /// <remarks>
        /// Prvky nemají focus klávesnice: políčko s kurzorem by hráči spolklo klávesy
        /// ovládání (A, B, čísla skupin) – proto výběr z nabídky místo psaní čísel.
        /// </remarks>
        private void AddCommandRows(VBoxContainer box)
        {
            var first = new HBoxContainer();
            box.AddChild(first);
            first.AddChild(CreateButton("DebugResources", "Suroviny +" + ResourceGrant.ToString(CultureInfo.InvariantCulture), AddResources));
            first.AddChild(CreateButton("DebugNotify", "Další hláška", SendNotification));

            var limit = new OptionButton { Name = "DebugLimit", FocusMode = Control.FocusModeEnum.None, TooltipText = "Limit populace (pro všechny hráče)" };
            foreach (int value in PopulationLimits)
            {
                limit.AddItem("Limit " + value.ToString(CultureInfo.InvariantCulture));
            }

            limit.Select(Array.IndexOf(PopulationLimits, Session.World.PopulationLimit));
            limit.ItemSelected += index => Session.Issue(new DebugSetPopulationLimitCommand(Player, Session.CommandTick, PopulationLimits[(int)index]));
            first.AddChild(limit);

            var second = new HBoxContainer();
            box.AddChild(second);
            var unit = new OptionButton { Name = "DebugUnit", FocusMode = Control.FocusModeEnum.None };
            foreach (UnitDef type in Session.Data.Units)
            {
                unit.AddItem(type.Name);
            }

            var owner = new OptionButton { Name = "DebugOwner", FocusMode = Control.FocusModeEnum.None };
            for (int player = 0; player < Session.Map.PlayerCount; player++)
            {
                owner.AddItem("hráč " + player.ToString(CultureInfo.InvariantCulture));
            }

            owner.Select(Player);
            second.AddChild(unit);
            second.AddChild(owner);
            Button create = CreateButton("DebugCreate", "Vytvořit", () => CreateUnit(Session.Data.Units[unit.Selected].Id, owner.Selected));
            create.TooltipText = "Jednotka vznikne uprostřed obrazovky.";
            second.AddChild(create);
        }

        private int Player => Session.Viewer.LocalPlayerId;

        private void AddResources() => Session.Issue(new DebugAddResourcesCommand(Player, Session.CommandTick, ResourceGrant));

        /// <summary>Každý stisk pošle hlášku dalšího druhu (jen druhy, které HUD ukazuje jako text).</summary>
        private void SendNotification()
        {
            NotificationKind[] kinds = Array.FindAll(Enum.GetValues<NotificationKind>(), MessageFeed.IsShown);
            Session.Issue(new DebugNotifyCommand(Player, Session.CommandTick, kinds[nextNotification % kinds.Length]));
            nextNotification++;
        }

        /// <summary>DETERMINISMUS: float se na Fix převádí jen tady; do příkazu jde hotové celé číslo.</summary>
        private void CreateUnit(string unitId, int ownerId)
            => Session.Issue(new DebugCreateUnitCommand(Player, Session.CommandTick, unitId, ownerId, FixConvert.GroundPoint(Camera.Focus.X, Camera.Focus.Y, Session.Map)));

        private static Button CreateButton(string name, string text, Action onPressed)
        {
            var button = new Button { Name = name, Text = text, FocusMode = Control.FocusModeEnum.None };
            button.Pressed += onPressed;
            return button;
        }

        /// <summary>Otevře panel a zapne všechny ladicí čáry (parametr <c>--debug</c>).</summary>
        public void ShowAll()
        {
            Visible = true;
            foreach (CheckBox toggle in toggles)
            {
                toggle.ButtonPressed = true; // vyvolá Toggled → zapne čáru
            }
        }

        /// <summary>F3 přepne viditelnost panelu.</summary>
        public override void _UnhandledInput(InputEvent @event)
        {
            if (Enabled && @event.IsActionPressed(InputActions.DebugPanel))
            {
                Visible = !Visible;
                GetViewport().SetInputAsHandled();
            }
        }

        /// <summary>Obnoví text statistik (jen když je panel vidět).</summary>
        public override void _Process(double delta)
        {
            sinceRefresh += delta;
            if (!Visible || sinceRefresh < TextRefreshSeconds)
            {
                return;
            }

            sinceRefresh = 0;
            World world = Session.World;
            string hash = Session.LastHashTick < 0
                ? "–"
                : Session.LastHash.ToString("X16", CultureInfo.InvariantCulture) + " (krok " + Session.LastHashTick.ToString(CultureInfo.InvariantCulture) + ")";
            stats.Text = string.Format(
                CultureInfo.InvariantCulture,
                "Krok: {0}\nHash: {1}\nKrok simulace: průměr {2:0.00} ms, max {3:0.00} ms\nFPS: {4:0}\nJednotky: {5} (nakresleno {6})",
                world.CurrentTick,
                hash,
                Session.Stats.Average,
                Session.Stats.Max,
                Engine.GetFramesPerSecond(),
                world.Entities.Count,
                Entities.DrawnUnits);
        }

        private static CheckBox CreateToggle(string text, Action<bool> onToggled)
        {
            var toggle = new CheckBox { Text = text, FocusMode = Control.FocusModeEnum.None };
            toggle.Toggled += on => onToggled(on);
            return toggle;
        }
    }
}
