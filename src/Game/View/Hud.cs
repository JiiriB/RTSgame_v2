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
    /// HUD úkolu 6.3: horní lišta surovin (ikona + množství, populace „aktuální / limit“)
    /// a hlášky pro hráče v levé části obrazovky. Stav simulace jen čte.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Rozhodování je v testované logice bez Godotu: obsah lišty v <see cref="ResourceBar"/>,
    /// hlášky (překlad, slučování, mizení) v <see cref="MessageFeed"/>. Tento uzel
    /// jen staví ovládací prvky Godotu a přepisuje jim text.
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

        /// <summary>Velikost písma lišty a hlášek.</summary>
        private const int FontSize = 18;

        /// <summary>Tloušťka obrysu písma (čitelnost nad pestrým terénem).</summary>
        private const int FontOutline = 4;

        /// <summary>Okraj HUD od hrany obrazovky (px).</summary>
        private const int ScreenMargin = 8;

        /// <summary>Kde začíná sloupec hlášek – podíl výšky obrazovky (pod ladicím panelem vlevo nahoře).</summary>
        private const float MessagesTopAnchor = 0.35f;

        /// <summary>Šířka sloupce hlášek (px).</summary>
        private const int MessagesWidth = 460;

        /// <summary>Barva zástupné ikony, když obrázek chybí.</summary>
        private static readonly Color PlaceholderIconColor = new Color(0.5f, 0.5f, 0.5f);

        /// <summary>Barva textu klikací hlášky (odliší ji od ostatních).</summary>
        private static readonly Color ClickableMessageColor = new Color(1f, 0.9f, 0.55f);

        private readonly List<Label> amountLabels = new List<Label>();
        private Label populationLabel = null!;
        private VBoxContainer messageColumn = null!;
        private MessageFeed feed = null!;
        private double clock;
        private int shownVersion = -1;

        /// <summary>Relace, ze které HUD čte.</summary>
        public GameSession Session { get; set; } = null!;

        /// <summary>Volá se po kliknutí na hlášku, která vybírá jednotky (živé vlastní jednotky).</summary>
        public event Action<IReadOnlyList<EntityId>>? UnitsRequested;

        private int Player => Session.Viewer.LocalPlayerId;

        /// <summary>Postaví lištu a sloupec hlášek.</summary>
        public override void _Ready()
        {
            feed = new MessageFeed(text => Tr(text));
            BuildResourceBar();
            BuildMessageColumn();
            RefreshResources();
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
            populationLabel.AddThemeColorOverride("font_color", ToColor(ResourceBar.ColorOf(ResourceBar.Classify(population, limit))));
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
        }

        /// <summary>Horní lišta: slot pro každou surovinu rasy hráče + populace.</summary>
        private void BuildResourceBar()
        {
            var panel = new PanelContainer { Name = "ResourceBar", MouseFilter = Control.MouseFilterEnum.Stop };
            panel.AddThemeStyleboxOverride("panel", PanelStyle());
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 18);
            panel.AddChild(row);

            // Sloty podle sady surovin RASY hráče – lišta nezná pevný seznam surovin.
            foreach (ResourceSlot slot in ResourceBar.Slots(Session.World, Session.Data, Player))
            {
                amountLabels.Add(AddSlot(row, slot.IconPath, Tr(slot.Name)));
            }

            populationLabel = AddSlot(row, PopulationIconPath, Tr("Populace"));

            // Vystředění: CenterContainer přes celou šířku obrazovky drží lištu uprostřed
            // při jakékoli šířce (i když se lišta změní). Kotvy přímo na panelu nestačí –
            // panel v okamžiku nastavení ještě nezná svou velikost.
            var center = new CenterContainer { Name = "ResourceBarRow", MouseFilter = Control.MouseFilterEnum.Ignore };
            center.AddChild(panel);
            AddChild(center);
            // Pozor: SetAnchorsPreset mění jen kotvy (odsazení přepočítá tak, aby prvek
            // zůstal, kde byl) – kotvy I odsazení nastaví až SetAnchorsAndOffsetsPreset.
            center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
            center.OffsetTop = ScreenMargin;
        }

        /// <summary>Jeden slot lišty: ikona + číslo, tooltip s názvem. Vrací popisek čísla.</summary>
        private static Label AddSlot(HBoxContainer row, string? iconPath, string tooltip)
        {
            var slot = new HBoxContainer { TooltipText = tooltip, MouseFilter = Control.MouseFilterEnum.Stop };
            slot.AddThemeConstantOverride("separation", 4);
            slot.AddChild(new TextureRect
            {
                Texture = LoadIcon(iconPath),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(IconSize, IconSize),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
            Label amount = CreateLabel();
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
            messageColumn.AddThemeConstantOverride("separation", 4);
            AddChild(messageColumn);
            // Levý okraj, svisle od MessagesTopAnchor výšky obrazovky. Řádky se smrští
            // na šířku textu (ShrinkBegin), sloupec jen určuje levý okraj a začátek.
            messageColumn.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
            messageColumn.AnchorTop = MessagesTopAnchor;
            messageColumn.AnchorBottom = MessagesTopAnchor;
            messageColumn.OffsetLeft = ScreenMargin;
            messageColumn.OffsetTop = 0;
            messageColumn.OffsetRight = ScreenMargin + MessagesWidth;
            messageColumn.OffsetBottom = 0;
        }

        /// <summary>Přestaví řádky hlášek podle <see cref="MessageFeed.Messages"/>.</summary>
        private void RebuildMessages()
        {
            foreach (Node child in messageColumn.GetChildren())
            {
                messageColumn.RemoveChild(child);
                child.QueueFree();
            }

            foreach (FeedMessage message in feed.Messages)
            {
                messageColumn.AddChild(message.SelectsUnits ? CreateClickableMessage(message) : CreateMessage(message));
            }
        }

        /// <summary>Obyčejná hláška – jen text, myš propouští do hry.</summary>
        private static Control CreateMessage(FeedMessage message)
        {
            var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
            panel.AddThemeStyleboxOverride("panel", PanelStyle());
            Label label = CreateLabel();
            label.Text = message.DisplayText;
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
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
                FocusMode = Control.FocusModeEnum.None,
            };
            button.AddThemeStyleboxOverride("normal", PanelStyle());
            button.AddThemeStyleboxOverride("hover", PanelStyle(0.85f));
            button.AddThemeStyleboxOverride("pressed", PanelStyle(0.95f));
            button.AddThemeFontSizeOverride("font_size", FontSize);
            button.AddThemeColorOverride("font_color", ClickableMessageColor);
            button.AddThemeColorOverride("font_hover_color", ClickableMessageColor);
            button.AddThemeColorOverride("font_outline_color", Colors.Black);
            button.AddThemeConstantOverride("outline_size", FontOutline);
            button.Pressed += () => UnitsRequested?.Invoke(message.LiveSubjects(Session.World, Player));
            return button;
        }

        /// <summary>Popisek s písmem HUD (velikost, černý obrys).</summary>
        private static Label CreateLabel()
        {
            var label = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", FontSize);
            label.AddThemeColorOverride("font_outline_color", Colors.Black);
            label.AddThemeConstantOverride("outline_size", FontOutline);
            return label;
        }

        /// <summary>Poloprůhledné tmavé pozadí panelu (vyšší <paramref name="alpha"/> = výraznější).</summary>
        private static StyleBoxFlat PanelStyle(float alpha = 0.65f)
        {
            var style = new StyleBoxFlat { BgColor = new Color(0.05f, 0.05f, 0.08f, alpha) };
            style.SetCornerRadiusAll(6);
            style.ContentMarginLeft = 10;
            style.ContentMarginRight = 10;
            style.ContentMarginTop = 4;
            style.ContentMarginBottom = 4;
            return style;
        }

        /// <summary>
        /// Načte ikonu z projektu; chybí-li (překlep, neimportovaný obrázek), vrátí
        /// šedý čtverec a ohlásí varování – hra kvůli ikoně nespadne.
        /// </summary>
        private static Texture2D LoadIcon(string? path)
        {
            if (path != null && ResourceLoader.Exists(path) && ResourceLoader.Load<Texture2D>(path) is Texture2D texture)
            {
                return texture;
            }

            if (path != null)
            {
                GD.PushWarning("HUD: ikona nenalezena, použije se zástupná: " + path);
            }

            Image image = Image.CreateEmpty(IconSize, IconSize, false, Image.Format.Rgba8);
            image.Fill(PlaceholderIconColor);
            return ImageTexture.CreateFromImage(image);
        }

        /// <summary>Převod barvy z logiky (bez Godotu) na barvu Godotu.</summary>
        private static Color ToColor(RgbColor color) => new Color(color.R, color.G, color.B);
    }
}
