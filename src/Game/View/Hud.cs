using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Rts.Game.Logic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Game.View
{
    /// <summary>
    /// HUD: horní lišta surovin (ikona + množství, populace „aktuální / limit“) a hlášky
    /// pro hráče v levé části obrazovky (úkol 6.3); spodní panel vybraných objektů
    /// (úkol 6.4, <see cref="SelectionPanelView"/>); minimapa (úkol 6.5,
    /// <see cref="MinimapView"/>). Stav simulace jen čte.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Rozhodování je v testované logice bez Godotu: obsah lišty v <see cref="ResourceBar"/>,
    /// hlášky (překlad, slučování, mizení) v <see cref="MessageFeed"/>. Tento uzel
    /// jen staví ovládací prvky Godotu a přepisuje jim text.
    /// </para>
    /// <para>
    /// Místo každé části určuje <see cref="HudLayout"/> (části se nepřekrývají);
    /// při změně velikosti okna se rozmístí znovu.
    /// </para>
    /// <para>
    /// Texty jdou přes systém překladů Godotu (<see cref="GodotObject.Tr"/>) – klíčem je
    /// český text (styl gettext). Dokud úkol 6.7 nepřidá soubory překladů, vrací
    /// <c>Tr</c> klíč beze změny a zobrazí se čeština.
    /// </para>
    /// </remarks>
    public partial class Hud : CanvasLayer
    {
        /// <summary>Ikona populace (pevná součást HUD, ne surovina z dat).</summary>
        private const string PopulationIconPath = "res://2Ddata/population.png";

        /// <summary>Velikost ikon v liště (px); zdrojové obrázky mají 128 px a zmenší se.</summary>
        private const int IconSize = 32;

        /// <summary>Nejmenší šířka čísla v liště (px) – aby lišta „neskákala“ při změně počtu číslic.</summary>
        private const int AmountMinWidth = 56;

        /// <summary>Mezera mezi hláškami (px).</summary>
        private const int MessageSeparation = 4;

        /// <summary>Barva textu klikací hlášky (odliší ji od ostatních).</summary>
        private static readonly Color ClickableMessageColor = new Color(1f, 0.9f, 0.55f);

        private readonly List<Label> amountLabels = new List<Label>();
        private Label populationLabel = null!;
        private VBoxContainer messageColumn = null!;
        private MessageFeed feed = null!;
        private double clock;
        private int shownVersion = -1;
        private SelectionPanelView selectionPanel = null!;
        private MinimapView minimap = null!;
        private Control resourceBarRow = null!;
        private Control resourceBarPanel = null!;
        private bool showingSample;

        /// <summary>Relace, ze které HUD čte.</summary>
        public GameSession Session { get; set; } = null!;

        /// <summary>Výběr místního hráče (z ovládání) – podle něj se plní spodní panel.</summary>
        public Selection Selection { get; set; } = null!;

        /// <summary>Kamera (minimapa: obrys pohledu, přesun kliknutím).</summary>
        public RtsCamera Camera { get; set; } = null!;

        /// <summary>Terén (minimapa: mlha).</summary>
        public TerrainView Terrain { get; set; } = null!;

        /// <summary>Zobrazení objektů (minimapa: budovy a ložiska).</summary>
        public EntityView Entities { get; set; } = null!;

        /// <summary>Panel výběru (kontrola HUD).</summary>
        public SelectionPanelView SelectionPanel => selectionPanel;

        /// <summary>Minimapa (kontrola HUD).</summary>
        public MinimapView Minimap => minimap;

        /// <summary>Pravé tlačítko na minimapě: bod mapy (x, z) v dlaždicích.</summary>
        public event Action<Vector2>? MinimapCommand;

        /// <summary>Levé tlačítko na minimapě v režimu útoku za pohybu: bod mapy (x, z).</summary>
        public event Action<Vector2>? MinimapAttackMove;

        /// <summary>Je zapnutý režim útoku za pohybu? (Minimapa podle něj mění význam levého tlačítka.)</summary>
        public Func<bool> IsAttackMoveMode { get; set; } = () => false;

        /// <summary>
        /// Volá se, když HUD chce vybrat jednotky: klik na hlášku (živí stavitelé)
        /// nebo na ikonu v mřížce panelu výběru (jedna jednotka).
        /// </summary>
        public event Action<IReadOnlyList<EntityId>>? UnitsRequested;

        /// <summary>Shift + klik v mřížce: odebrat jednotku z výběru.</summary>
        public event Action<EntityId>? UnitRemoveRequested;

        /// <summary>Klik v nabídce staveb (id budovy).</summary>
        public event Action<string>? BuildRequested;

        /// <summary>Klik na ikonu schopnosti (číslo klávesy).</summary>
        public event Action<int>? AbilityRequested;

        private int Player => Session.Viewer.LocalPlayerId;

        /// <summary>Postaví lištu a sloupec hlášek.</summary>
        public override void _Ready()
        {
            feed = new MessageFeed(text => Tr(text));
            BuildResourceBar();
            BuildMessageColumn();
            selectionPanel = new SelectionPanelView { Name = "SelectionPanel", Session = Session, Selection = Selection };
            selectionPanel.UnitsRequested += units => UnitsRequested?.Invoke(units);
            selectionPanel.UnitRemoveRequested += id => UnitRemoveRequested?.Invoke(id);
            selectionPanel.BuildRequested += id => BuildRequested?.Invoke(id);
            selectionPanel.AbilityRequested += slot => AbilityRequested?.Invoke(slot);
            AddChild(selectionPanel);
            minimap = new MinimapView { Name = "Minimap", Session = Session, Camera = Camera, Terrain = Terrain, Entities = Entities, IsAttackMoveMode = IsAttackMoveMode };
            minimap.AttackMoveRequested += point => MinimapAttackMove?.Invoke(point);
            minimap.CommandRequested += point => MinimapCommand?.Invoke(point);
            AddChild(minimap);
            RefreshResources();
            GetViewport().SizeChanged += ApplyLayout;
            ApplyLayout();
        }

        /// <summary>Odhlásí se od okna (to žije déle než HUD).</summary>
        public override void _ExitTree() => GetViewport().SizeChanged -= ApplyLayout;

        /// <summary>Rozmístí části HUD podle velikosti okna.</summary>
        private void ApplyLayout()
        {
            Vector2 size = GetViewport().GetVisibleRect().Size;
            HudLayout layout = HudLayout.For(size.X, size.Y);
            HudStyle.Place(resourceBarRow, layout.ResourceBar);
            HudStyle.Place(messageColumn, layout.Messages);
            HudStyle.Place(selectionPanel, layout.SelectionPanel);
            HudStyle.Place(minimap, layout.Minimap);
            RebuildMessages(); // jiná výška sloupce = jiný počet hlášek
        }

        /// <summary>Místo panelu výběru zabere ukázkový obsah (kontrola HUD); simulace se netýká.</summary>
        public void ShowSample(SelectionPanelContent sample)
        {
            showingSample = true;
            selectionPanel.Show(sample);
        }

        /// <summary>Konec ukázek: panel zase ukazuje výběr (kontrola HUD).</summary>
        public void EndSamples() => showingSample = false;

        /// <summary>Skutečné obdélníky částí HUD (kontrola HUD). Hlášky = celý jejich sloupec.</summary>
        public IEnumerable<(string Name, Rect2 Rect)> Parts()
        {
            yield return ("lišta surovin", resourceBarPanel.GetGlobalRect());
            yield return ("hlášky", messageColumn.GetGlobalRect());
            yield return ("panel výběru", selectionPanel.GetGlobalRect());
            yield return ("minimapa", minimap.GetGlobalRect());
        }

        /// <summary>
        /// Přepíše množství surovin a populaci – volá se po kroku simulace (jindy se
        /// stav nemění, takže každý snímek by to byla zbytečná práce).
        /// </summary>
        public void RefreshResources()
        {
            List<ResourceSlot> slots = ResourceBar.Slots(Session.World, Session.Data, Player);
            for (int i = 0; i < slots.Count && i < amountLabels.Count; i++)
            {
                amountLabels[i].Text = slots[i].Amount.ToString(CultureInfo.InvariantCulture);
            }

            int population = Session.World.GetPopulation(Player);
            int limit = Session.World.PopulationLimit;
            populationLabel.Text = ResourceBar.PopulationText(population, limit);
            populationLabel.AddThemeColorOverride("font_color", HudStyle.ToColor(ResourceBar.ColorOf(ResourceBar.Classify(population, limit))));
        }

        /// <summary>Převezme nové hlášky, nechá staré zmizet a při změně přestaví řádky.</summary>
        public override void _Process(double delta)
        {
            if (Session == null)
            {
                return;
            }

            clock += delta;
            foreach (PlayerNotification notification in Session.TakeLocalNotifications())
            {
                feed.Add(notification, clock);
            }

            feed.Expire(clock);
            if (feed.Version != shownVersion)
            {
                shownVersion = feed.Version;
                RebuildMessages();
            }

            // Panel výběru se obnovuje každý snímek: výběr se mění kliknutím kdykoli,
            // ne jen krokem simulace. Prvky se přestaví jen při změně rozložení.
            if (!showingSample)
            {
                selectionPanel.Refresh();
            }
        }

        /// <summary>Horní lišta: slot pro každou surovinu rasy hráče + populace.</summary>
        private void BuildResourceBar()
        {
            var panel = new PanelContainer { Name = "ResourceBar", MouseFilter = Control.MouseFilterEnum.Stop };
            panel.AddThemeStyleboxOverride("panel", HudStyle.PanelStyle());
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 18);
            panel.AddChild(row);

            // Sloty podle sady surovin RASY hráče – lišta nezná pevný seznam surovin.
            foreach (ResourceSlot slot in ResourceBar.Slots(Session.World, Session.Data, Player))
            {
                amountLabels.Add(AddSlot(row, slot.IconPath, Tr(slot.Name)));
            }

            populationLabel = AddSlot(row, PopulationIconPath, Tr("Populace"));

            // Vystředění: CenterContainer přes celý pás lišty (HudLayout.ResourceBar) drží
            // lištu uprostřed při jakékoli šířce (i když se lišta změní).
            var center = new CenterContainer { Name = "ResourceBarRow", MouseFilter = Control.MouseFilterEnum.Ignore };
            center.AddChild(panel);
            AddChild(center);
            resourceBarRow = center;
            resourceBarPanel = panel;
        }

        /// <summary>Jeden slot lišty: ikona + číslo, tooltip s názvem. Vrací popisek čísla.</summary>
        private static Label AddSlot(HBoxContainer row, string? iconPath, string tooltip)
        {
            var slot = new HBoxContainer { TooltipText = tooltip, MouseFilter = Control.MouseFilterEnum.Stop };
            slot.AddThemeConstantOverride("separation", 4);
            slot.AddChild(HudStyle.CreateIcon(HudStyle.LoadIcon(iconPath, IconSize), IconSize));
            Label amount = HudStyle.CreateLabel();
            amount.CustomMinimumSize = new Vector2(AmountMinWidth, 0);
            amount.VerticalAlignment = VerticalAlignment.Center;
            slot.AddChild(amount);
            row.AddChild(slot);
            return amount;
        }

        /// <summary>Sloupec hlášek v levé části obrazovky (nejnovější dole).</summary>
        private void BuildMessageColumn()
        {
            messageColumn = new VBoxContainer { Name = "Messages", MouseFilter = Control.MouseFilterEnum.Ignore };
            // Řádky se smrští na šířku textu (ShrinkBegin); místo sloupce určuje HudLayout.
            messageColumn.AddThemeConstantOverride("separation", MessageSeparation);
            AddChild(messageColumn);
        }

        /// <summary>
        /// Přestaví řádky hlášek podle <see cref="MessageFeed.Messages"/>. Sloupec má pevnou
        /// výšku (končí nad panelem výběru): když se všechny hlášky nevejdou, vynechají
        /// se nejstarší – nejnovější je pro hráče nejdůležitější.
        /// </summary>
        private void RebuildMessages()
        {
            foreach (Node child in messageColumn.GetChildren())
            {
                messageColumn.RemoveChild(child);
                child.QueueFree();
            }

            float room = HudLayout.For(GetViewport().GetVisibleRect().Size.X, GetViewport().GetVisibleRect().Size.Y).Messages.Height;
            int first = feed.Messages.Count;
            while (first > 0)
            {
                room -= MessageSize(feed.Messages[first - 1].DisplayText).Y + MessageSeparation;
                if (room < 0)
                {
                    break;
                }

                first--;
            }

            for (int i = first; i < feed.Messages.Count; i++)
            {
                FeedMessage message = feed.Messages[i];
                messageColumn.AddChild(message.SelectsUnits ? CreateClickableMessage(message) : CreateMessage(message));
            }
        }

        /// <summary>
        /// Velikost řádku hlášky: krátká podle textu, dlouhá na šířku sloupce a zalomená
        /// do víc řádků (aby nepřečnívala přes ostatní části HUD).
        /// </summary>
        private Vector2 MessageSize(string text)
        {
            StyleBoxFlat style = HudStyle.PanelStyle();
            Vector2 padding = style.GetMinimumSize();
            Font font = messageColumn.GetThemeDefaultFont();
            float single = font.GetStringSize(text, HorizontalAlignment.Left, -1, HudStyle.FontSize).X;
            // +1: zaokrouhlení šířky textu nahoru, aby se krátká hláška nezalomila.
            float width = Mathf.Min(Mathf.Ceil(single) + 1, HudLayout.MessagesWidth - padding.X);
            float height = font.GetMultilineStringSize(text, HorizontalAlignment.Left, width, HudStyle.FontSize).Y;
            return new Vector2(width, Mathf.Ceil(height)) + padding;
        }

        /// <summary>Obyčejná hláška – jen text, myš propouští do hry.</summary>
        private Control CreateMessage(FeedMessage message)
        {
            var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, CustomMinimumSize = MessageSize(message.DisplayText) };
            panel.AddThemeStyleboxOverride("panel", HudStyle.PanelStyle());
            Label label = HudStyle.CreateLabel();
            label.Text = message.DisplayText;
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            panel.AddChild(label);
            return panel;
        }

        /// <summary>Klikací hláška („Stavitel nemá co těžit“) – klik vybere stavitele.</summary>
        private Control CreateClickableMessage(FeedMessage message)
        {
            var button = new Button
            {
                Text = message.DisplayText,
                Alignment = HorizontalAlignment.Left,
                TooltipText = Tr("Kliknutím vybereš stavitele."),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = MessageSize(message.DisplayText),
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
                FocusMode = Control.FocusModeEnum.None,
            };
            button.AddThemeStyleboxOverride("normal", HudStyle.PanelStyle());
            button.AddThemeStyleboxOverride("hover", HudStyle.PanelStyle(0.85f));
            button.AddThemeStyleboxOverride("pressed", HudStyle.PanelStyle(0.95f));
            button.AddThemeFontSizeOverride("font_size", HudStyle.FontSize);
            button.AddThemeColorOverride("font_color", ClickableMessageColor);
            button.AddThemeColorOverride("font_hover_color", ClickableMessageColor);
            button.AddThemeColorOverride("font_outline_color", Colors.Black);
            button.AddThemeConstantOverride("outline_size", HudStyle.FontOutline);
            button.Pressed += () => UnitsRequested?.Invoke(message.LiveSubjects(Session.World, Player));
            return button;
        }
    }
}
