using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;
using Rts.Game.Logic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.View
{
    /// <summary>
    /// Spodní panel vybraných objektů (úkol 6.4): jedna jednotka (portrét, název,
    /// životy, brnění, útok, dosah, rychlost, schopnosti s cooldownem), víc jednotek
    /// (mřížka ikon s pruhy životů, klik vybere jednu), budova (životy, stav stavby,
    /// fronta výroby s tlačítky a průběhem). Stav jen čte; výroba a rušení jdou
    /// jako Commandy.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Co ukázat, rozhoduje testovaná logika <see cref="SelectionPanelBuilder"/>
    /// (i pravidla mlhy války). Tento uzel jen staví ovládací prvky Godotu.
    /// </para>
    /// <para>
    /// Dvě rychlosti obnovy: když se změní <see cref="SelectionPanelContent.LayoutKey"/>
    /// (jiný výběr, jiná fronta), prvky se postaví znovu; jinak se jen zavolají
    /// „aktualizátory“ – funkce zapamatované při stavbě, které přepíšou čísla a pruhy.
    /// Vytvářet a mazat prvky Godotu každý snímek by bylo zbytečně drahé a tlačítko
    /// by se pod kurzorem neustále měnilo (klik by se ztrácel).
    /// </para>
    /// <para>
    /// Velikost a místo určuje <see cref="HudLayout"/> a jsou stejné pro každý druh
    /// výběru. Kontejnery Godotu se samy zvětšují podle obsahu – proto je mezi panelem
    /// a obsahem ořezávací prvek (<see cref="content"/>) bez vlastní nejmenší velikosti.
    /// Že se obsah vejde bez oříznutí, hlídá <see cref="HudCheck"/>.
    /// </para>
    /// </remarks>
    public partial class SelectionPanelView : PanelContainer
    {
        /// <summary>Velikost velkého portrétu (px).</summary>
        private const int PortraitSize = 96;

        /// <summary>Velikost ikony v mřížce jednotek a ve frontě (px).</summary>
        private const int SmallPortraitSize = 40;

        /// <summary>Velikost ikony schopnosti (px).</summary>
        private const int AbilityIconSize = 48;

        /// <summary>Velikost ikony suroviny v ceně (px).</summary>
        private const int CostIconSize = 16;

        /// <summary>Počet sloupců mřížky jednotek.</summary>
        private const int GridColumns = 19;

        /// <summary>Počet sloupců mřížky, když je vedle ní nabídka staveb.</summary>
        private const int GridColumnsWithBuildMenu = 12;

        /// <summary>Počet sloupců ikon schopností, když je vedle nich nabídka staveb.</summary>
        private const int AbilityColumnsWithBuildMenu = 2;

        /// <summary>Kolik tlačítek staveb je pod sebou; další budovy jdou do dalšího sloupce.</summary>
        private const int BuildMenuRows = 2;

        /// <summary>Šířka pruhu životů / many v podrobnostech (px).</summary>
        private const int StatBarWidth = 220;

        /// <summary>Výška velkého pruhu (px).</summary>
        private const int StatBarHeight = 14;

        /// <summary>Výška malého pruhu pod ikonou (px).</summary>
        private const int SmallBarHeight = 5;

        /// <summary>Průhlednost tlačítka výroby, na které hráč nemá suroviny.</summary>
        private const float UnaffordableAlpha = 0.45f;

        /// <summary>Okraj obsahu tlačítka výroby (px).</summary>
        private static readonly Vector2 ProduceButtonPadding = new Vector2(20, 8);

        /// <summary>Barva pruhu many.</summary>
        private static readonly Color ManaColor = new Color(0.3f, 0.5f, 1f);

        /// <summary>Barva pruhu průběhu (stavba, výroba).</summary>
        private static readonly Color ProgressColor = new Color(0.95f, 0.75f, 0.25f);

        /// <summary>Barva překryvu ikony schopnosti na cooldownu.</summary>
        private static readonly Color CooldownOverlayColor = new Color(0f, 0f, 0f, 0.65f);

        /// <summary>Barva textu „proč jednotka čeká“.</summary>
        private static readonly Color WarningColor = new Color(1f, 0.55f, 0.35f);

        private readonly List<Action<SelectionPanelContent>> updaters = new List<Action<SelectionPanelContent>>();
        private Control content = null!;
        private Control? body;
        private string layoutKey = string.Empty;

        /// <summary>Relace, ze které panel čte a do které posílá Commandy.</summary>
        public GameSession Session { get; set; } = null!;

        /// <summary>Výběr místního hráče.</summary>
        public Selection Selection { get; set; } = null!;

        /// <summary>Klik na ikonu v mřížce – vybrat jen tuto jednotku.</summary>
        public event Action<IReadOnlyList<EntityId>>? UnitsRequested;

        /// <summary>Shift + klik na ikonu v mřížce – odebrat jednotku z výběru.</summary>
        public event Action<EntityId>? UnitRemoveRequested;

        /// <summary>Klik v nabídce staveb: id budovy, kterou chce hráč stavět.</summary>
        public event Action<string>? BuildRequested;

        /// <summary>Klik na ikonu schopnosti: číslo klávesy (<see cref="AbilityTool.Hotkeys"/>).</summary>
        public event Action<int>? AbilityRequested;

        private int Player => Session.Viewer.LocalPlayerId;

        /// <summary>Kolik místa potřebuje aktuální obsah (kontrola HUD).</summary>
        public Vector2 ContentSize => body?.GetCombinedMinimumSize() ?? Vector2.Zero;

        /// <summary>Kolik místa na obsah panel má (kontrola HUD).</summary>
        public Vector2 ContentRoom => content.Size;

        /// <summary>Připraví pozadí a ořezávací prvek; místo na obrazovce nastaví <see cref="Hud"/>.</summary>
        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Stop;
            AddThemeStyleboxOverride("panel", HudStyle.PanelStyle(0.8f));
            content = new Control { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
            AddChild(content);
            Visible = false;
        }

        /// <summary>Obnoví panel podle aktuálního výběru (volá HUD každý snímek).</summary>
        public void Refresh()
        {
            if (Session == null || Selection == null || content == null)
            {
                return;
            }

            Show(SelectionPanelBuilder.Describe(Session.World, Session.Data, Session.Viewer, Selection));
        }

        /// <summary>Ukáže daný obsah (z výběru, nebo ukázku kontroly HUD).</summary>
        public void Show(SelectionPanelContent shown)
        {
            Visible = shown.Kind != SelectionPanelKind.None;
            if (shown.LayoutKey != layoutKey)
            {
                layoutKey = shown.LayoutKey;
                Rebuild(shown);
            }

            foreach (Action<SelectionPanelContent> update in updaters)
            {
                update(shown);
            }
        }

        /// <summary>Postaví prvky panelu znovu pro nové rozložení.</summary>
        private void Rebuild(SelectionPanelContent shown)
        {
            updaters.Clear();
            if (body != null)
            {
                content.RemoveChild(body);
                body.QueueFree();
            }

            body = shown.Kind switch
            {
                SelectionPanelKind.SingleUnit => BuildUnit(shown),
                SelectionPanelKind.UnitGrid => BuildGrid(shown),
                SelectionPanelKind.Building => BuildBuilding(shown.Building!),
                _ => null,
            };
            if (body != null)
            {
                content.AddChild(body);
                body.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            }
        }

        // ------------------------------------------------------------------
        // Jedna jednotka
        // ------------------------------------------------------------------

        /// <summary>Podrobnosti jedné jednotky: portrét | údaje | schopnosti | nabídka staveb.</summary>
        private Control BuildUnit(SelectionPanelContent shown)
        {
            UnitPanelInfo unit = shown.Unit!;
            HBoxContainer row = Row(12);
            row.AddChild(HudStyle.CreatePortrait(unit.Portrait, PortraitSize));

            VBoxContainer details = Column(4);
            row.AddChild(details);
            details.AddChild(Text(Tr(unit.Name), HudStyle.FontSize));
            AddHealthRow(details, c => (c.Unit!.Hp, c.Unit.MaxHp));
            if (unit.MaxMana > 0)
            {
                AddBarRow(details, ManaColor, c => (c.Unit!.Mana, c.Unit.MaxMana));
            }

            var stats = new GridContainer { Columns = 2, MouseFilter = MouseFilterEnum.Ignore };
            stats.AddThemeConstantOverride("h_separation", 24);
            details.AddChild(stats);
            stats.AddChild(Text(Tr("Brnění") + ": " + unit.Armor.ToString(CultureInfo.InvariantCulture) + " (" + Tr(unit.ArmorTypeName) + ")", HudStyle.SmallFontSize));
            string attack = unit.Damage > 0
                ? unit.Damage.ToString(CultureInfo.InvariantCulture) + " (" + Tr(unit.DamageTypeName) + ")"
                : "–";
            stats.AddChild(Text(Tr("Útok") + ": " + attack, HudStyle.SmallFontSize));
            stats.AddChild(Text(Tr("Dosah") + ": " + (unit.Damage > 0 ? unit.RangeText : "–"), HudStyle.SmallFontSize));
            stats.AddChild(Text(Tr("Rychlost") + ": " + unit.SpeedText + " " + Tr("dlaždice/s"), HudStyle.SmallFontSize));

            if (unit.Abilities.Count > 0)
            {
                VBoxContainer abilities = Column(4);
                abilities.AddChild(Text(Tr("Schopnosti"), HudStyle.SmallFontSize));

                // Vedle nabídky staveb jen dva sloupce, jinak by se obsah nevešel na šířku.
                var icons = new GridContainer { Columns = shown.BuildOptions.Count > 0 ? AbilityColumnsWithBuildMenu : unit.Abilities.Count, MouseFilter = MouseFilterEnum.Ignore };
                icons.AddThemeConstantOverride("h_separation", 6);
                icons.AddThemeConstantOverride("v_separation", 6);
                abilities.AddChild(icons);
                for (int i = 0; i < unit.Abilities.Count; i++)
                {
                    icons.AddChild(BuildAbilityIcon(unit.Abilities[i], i, unit.IsOwn));
                }

                row.AddChild(abilities);
            }

            if (shown.BuildOptions.Count > 0)
            {
                row.AddChild(BuildBuildMenu(shown));
            }

            return row;
        }

        /// <summary>
        /// Ikona schopnosti: zástupná ikona, tmavý překryv shora úměrný zbývajícímu
        /// cooldownu a počet sekund; tooltip s popisem. Aktivní schopnost vlastní
        /// jednotky má v rohu písmeno klávesy a klik na ni začne vybírat cíl.
        /// </summary>
        private Control BuildAbilityIcon(AbilityInfo ability, int index, bool own)
        {
            bool usable = own && ability.Slot != AbilityTool.NoSlot;
            Control icon = HudStyle.CreatePortrait(ability.Icon, AbilityIconSize);
            icon.MouseFilter = MouseFilterEnum.Stop;
            icon.TooltipText = AbilityTooltip(ability) + (usable ? "\n\n" + Tr("Klávesa") + ": " + AbilityTool.Hotkeys[ability.Slot] : string.Empty);
            icon.Name = "Ability" + index.ToString(CultureInfo.InvariantCulture);

            var overlay = new ColorRect { Color = CooldownOverlayColor, MouseFilter = MouseFilterEnum.Ignore };
            icon.AddChild(overlay);
            overlay.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
            Label seconds = HudStyle.CreateLabel(HudStyle.FontSize);
            seconds.HorizontalAlignment = HorizontalAlignment.Center;
            seconds.VerticalAlignment = VerticalAlignment.Center;
            icon.AddChild(seconds);
            seconds.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            if (usable)
            {
                Label key = Text(AbilityTool.Hotkeys[ability.Slot], HudStyle.SmallFontSize);
                icon.AddChild(key);
                key.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
                key.Position = new Vector2(5, 0);
                int slot = ability.Slot;
                icon.GuiInput += input =>
                {
                    if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
                    {
                        AbilityRequested?.Invoke(slot);
                        icon.AcceptEvent();
                    }
                };
            }

            updaters.Add(content =>
            {
                AbilityInfo current = content.Unit!.Abilities[index];
                // Překryv: kotva dolního okraje = zbývající podíl cooldownu (1 = celá ikona).
                overlay.AnchorBottom = current.CooldownFraction;
                overlay.OffsetBottom = 0;
                overlay.Visible = current.IsCoolingDown;
                seconds.Text = current.IsCoolingDown ? PanelFormat.CeilSeconds(current.CooldownLeftTicks).ToString(CultureInfo.InvariantCulture) : string.Empty;
            });
            return icon;
        }

        /// <summary>Tooltip schopnosti: název, druh, cena v maně, cooldown a popis.</summary>
        private string AbilityTooltip(AbilityInfo ability)
        {
            var text = new StringBuilder(Tr(ability.Name)).Append(" (").Append(Tr(PanelFormat.AbilityTypeText(ability.Type))).Append(')');
            if (ability.ManaCost > 0)
            {
                text.Append('\n').Append(Tr("Mana")).Append(": ").Append(ability.ManaCost.ToString(CultureInfo.InvariantCulture));
            }

            if (ability.CooldownTicks > 0)
            {
                text.Append('\n').Append(Tr("Cooldown")).Append(": ")
                    .Append(PanelFormat.CeilSeconds(ability.CooldownTicks).ToString(CultureInfo.InvariantCulture)).Append(" s");
            }

            if (ability.Description.Length > 0)
            {
                text.Append("\n\n").Append(Tr(ability.Description));
            }

            return text.ToString();
        }

        // ------------------------------------------------------------------
        // Víc jednotek
        // ------------------------------------------------------------------

        /// <summary>
        /// Mřížka ikon vybraných jednotek s pruhy životů; klik vybere jednu, Shift + klik
        /// ji odebere. Je-li mezi nimi stavitel, vpravo je nabídka staveb.
        /// </summary>
        private Control BuildGrid(SelectionPanelContent content)
        {
            var grid = new GridContainer { Columns = content.BuildOptions.Count > 0 ? GridColumnsWithBuildMenu : GridColumns, MouseFilter = MouseFilterEnum.Ignore };
            grid.AddThemeConstantOverride("h_separation", 4);
            grid.AddThemeConstantOverride("v_separation", 4);

            for (int i = 0; i < content.Grid.Count; i++)
            {
                UnitGridEntry entry = content.Grid[i];
                int index = i;
                Button cell = IconButton(entry.Portrait, Tr(entry.Name) + "\n" + Tr("Kliknutím vybereš jen tuto jednotku.") + "\n" + Tr("Shift + klik ji odebere z výběru."));
                EntityId id = entry.Id;
                cell.Name = "Unit" + index.ToString(CultureInfo.InvariantCulture);
                cell.Pressed += () =>
                {
                    if (Input.IsActionPressed(InputActions.SelectionAdd))
                    {
                        UnitRemoveRequested?.Invoke(id);
                    }
                    else
                    {
                        UnitsRequested?.Invoke(new[] { id });
                    }
                };

                VBoxContainer stack = (VBoxContainer)cell.GetChild(0);
                ProgressBar bar = HudStyle.CreateBar(SmallPortraitSize, SmallBarHeight, HudStyle.ToColor(PanelFormat.HealthyColor));
                stack.AddChild(bar);
                updaters.Add(c =>
                {
                    float fraction = c.Grid[index].HpFraction;
                    HudStyle.SetBar(bar, fraction, HudStyle.ToColor(PanelFormat.HealthColor(fraction)));
                });
                grid.AddChild(cell);
            }

            if (content.GridOverflow > 0)
            {
                // Do volného místa mřížky za poslední ikonou – nezabere další řádek.
                grid.AddChild(Text("+" + content.GridOverflow.ToString(CultureInfo.InvariantCulture), HudStyle.SmallFontSize));
            }

            if (content.BuildOptions.Count == 0)
            {
                return grid;
            }

            HBoxContainer row = Row(12);
            row.AddChild(grid);
            row.AddChild(BuildBuildMenu(content));
            return row;
        }

        // ------------------------------------------------------------------
        // Nabídka staveb
        // ------------------------------------------------------------------

        /// <summary>
        /// Nabídka staveb stavitele: tlačítko s cenou pro každou budovu; klik začne
        /// umisťovat stavbu (stejný režim jako klávesa B).
        /// </summary>
        private Control BuildBuildMenu(SelectionPanelContent shown)
        {
            VBoxContainer column = Column(4);
            column.AddChild(Text(Tr("Stavby"), HudStyle.SmallFontSize));
            var menu = new GridContainer { Columns = (shown.BuildOptions.Count + BuildMenuRows - 1) / BuildMenuRows, MouseFilter = MouseFilterEnum.Ignore };
            menu.AddThemeConstantOverride("h_separation", 6);
            menu.AddThemeConstantOverride("v_separation", 4);
            column.AddChild(menu);
            for (int i = 0; i < shown.BuildOptions.Count; i++)
            {
                BuildOption option = shown.BuildOptions[i];
                int index = i;
                string name = Tr(option.Name) + (option.HasShortcut ? " (B)" : string.Empty);
                string tooltip = CostTooltip(name, option.Cost) + "\n" + Tr("Čas stavby") + ": " + option.BuildSeconds.ToString(CultureInfo.InvariantCulture) + " s";
                Button button = CostButton(option.Portrait, name, option.Cost, tooltip, c => c.BuildOptions[index].CanAfford);
                button.Name = "Build" + index.ToString(CultureInfo.InvariantCulture);
                button.Pressed += () => BuildRequested?.Invoke(option.BuildingId);
                menu.AddChild(button);
            }

            return column;
        }

        // ------------------------------------------------------------------
        // Budova
        // ------------------------------------------------------------------

        /// <summary>Budova: portrét | životy a stav | výroba (jen vlastní hotová budova).</summary>
        private Control BuildBuilding(BuildingPanelInfo building)
        {
            HBoxContainer row = Row(16);
            row.AddChild(HudStyle.CreatePortrait(building.Portrait, PortraitSize));

            VBoxContainer details = Column(4);
            row.AddChild(details);
            details.AddChild(Text(Tr(building.Name), HudStyle.FontSize));
            if (!building.IsLive)
            {
                // Nepřátelská budova v mlze: jen naposledy viděný stav – žádná čísla.
                details.AddChild(Text(Tr("Naposledy viděno – aktuální stav neznámý."), HudStyle.SmallFontSize));
                return row;
            }

            AddHealthRow(details, c => (c.Building!.Hp, c.Building.MaxHp));
            details.AddChild(Text(Tr("Brnění") + ": " + building.Armor.ToString(CultureInfo.InvariantCulture) + " (" + Tr(building.ArmorTypeName) + ")", HudStyle.SmallFontSize));
            if (building.IsOwn)
            {
                // Bod shromáždění slovy (barvu vlajky na mapě nerozezná každý).
                Label rally = Text(string.Empty, HudStyle.SmallFontSize);
                rally.Name = "Rally";
                details.AddChild(rally);
                updaters.Add(c =>
                {
                    RallyPointInfo? info = c.Building!.Rally;
                    rally.Visible = info != null;
                    if (info != null)
                    {
                        rally.Text = PlayerNotification.Format(Tr(RallyPointInfo.TextOf(info.Kind)), new[] { Tr(info.TargetName) });
                        rally.AddThemeColorOverride("font_color", HudStyle.ToColor(RallyPointInfo.ColorOf(info.Kind)));
                    }
                });
            }

            if (building.State != BuildingState.Complete)
            {
                Label state = Text(string.Empty, HudStyle.SmallFontSize);
                details.AddChild(state);
                ProgressBar progress = HudStyle.CreateBar(StatBarWidth, StatBarHeight, ProgressColor);
                details.AddChild(progress);
                updaters.Add(c =>
                {
                    BuildingPanelInfo current = c.Building!;
                    state.Text = current.State == BuildingState.Foundation
                        ? Tr("Základy – čeká se na uvolnění plochy.")
                        : Tr("Stavba") + ": " + current.ConstructionPercent.ToString(CultureInfo.InvariantCulture) + " %";
                    HudStyle.SetBar(progress, current.ConstructionPercent / 100f, ProgressColor);
                });
            }

            if (building.IsOwn && (building.Options.Count > 0 || building.Queue.Count > 0))
            {
                row.AddChild(BuildProduction(building));
            }

            return row;
        }

        /// <summary>
        /// Výroba: tlačítka jednotek (s cenou) a fronta (sloty do limitu, klik zruší
        /// položku), pod ní průběh první položky; důvod čekání je vedle nadpisu.
        /// </summary>
        private Control BuildProduction(BuildingPanelInfo building)
        {
            VBoxContainer column = Column(6);
            // Důvod čekání je vedle nadpisu: řádek existuje vždy, takže se panel nemění.
            HBoxContainer title = Row(12);
            title.AddChild(Text(Tr("Výroba"), HudStyle.SmallFontSize));
            Label hold = Text(string.Empty, HudStyle.SmallFontSize);
            hold.AddThemeColorOverride("font_color", WarningColor);
            title.AddChild(hold);
            column.AddChild(title);

            HBoxContainer options = Row(6);
            column.AddChild(options);
            for (int i = 0; i < building.Options.Count; i++)
            {
                options.AddChild(BuildProduceButton(building.Options[i], i));
            }

            HBoxContainer queue = Row(4);
            column.AddChild(queue);
            for (int i = 0; i < building.QueueLimit; i++)
            {
                queue.AddChild(i < building.Queue.Count ? BuildQueueSlot(building.Queue[i]) : EmptySlot());
            }

            ProgressBar progress = HudStyle.CreateBar(StatBarWidth, SmallBarHeight * 2, ProgressColor);
            column.AddChild(progress);
            updaters.Add(c =>
            {
                BuildingPanelInfo current = c.Building!;
                progress.Visible = current.Queue.Count > 0;
                if (current.Queue.Count > 0)
                {
                    HudStyle.SetBar(progress, current.Queue[0].Progress, ProgressColor);
                }

                string? reason = PanelFormat.HoldText(current.Hold);
                hold.Text = reason == null ? string.Empty : Tr(reason);
                hold.Visible = reason != null;
            });
            return column;
        }

        /// <summary>Tlačítko výroby: portrét, název a cena (ikony surovin); klik = ProduceUnitCommand.</summary>
        private Button BuildProduceButton(ProduceOption option, int index)
        {
            Button button = CostButton(option.Portrait, Tr(option.Name), option.Cost, ProduceTooltip(option), c => c.Building!.Options[index].CanAfford);
            string unitId = option.UnitId;
            button.Pressed += () =>
            {
                // Simulace rozhodne (suroviny, populace, plná fronta); odmítnutí přijde hláškou.
                if (Selection.Kind == SelectionKind.OwnBuilding)
                {
                    Session.Issue(new ProduceUnitCommand(Player, Session.CommandTick, Selection.Single, unitId));
                }
            };
            return button;
        }

        /// <summary>
        /// Tlačítko „portrét, název, cena s ikonami surovin“ (výroba i stavby).
        /// Bez surovin je poloprůhledné, ale funkční.
        /// </summary>
        /// <param name="portrait">Portrét.</param>
        /// <param name="name">Přeložený název.</param>
        /// <param name="price">Cena.</param>
        /// <param name="tooltip">Text tooltipu.</param>
        /// <param name="canAfford">Má hráč na cenu? Čte se při každé obnově panelu.</param>
        private Button CostButton(Portrait portrait, string name, IReadOnlyList<ResourceAmount> price, string tooltip, Func<SelectionPanelContent, bool> canAfford)
        {
            var button = new Button { FocusMode = FocusModeEnum.None, TooltipText = tooltip };
            button.AddThemeStyleboxOverride("normal", HudStyle.PanelStyle(0.5f));
            button.AddThemeStyleboxOverride("hover", HudStyle.PanelStyle(0.9f));
            button.AddThemeStyleboxOverride("pressed", HudStyle.PanelStyle(1f));

            HBoxContainer content = Row(6);
            content.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            content.AddChild(HudStyle.CreatePortrait(portrait, SmallPortraitSize));
            VBoxContainer text = Column(0);
            text.AddChild(Text(name, HudStyle.SmallFontSize));
            HBoxContainer cost = Row(4);
            foreach (ResourceAmount amount in price)
            {
                cost.AddChild(HudStyle.CreateIcon(HudStyle.LoadIcon(Session.Data.GetResource(amount.ResourceId).Icon, CostIconSize), CostIconSize));
                cost.AddChild(Text(amount.Amount.ToString(CultureInfo.InvariantCulture), HudStyle.SmallFontSize));
            }

            text.AddChild(cost);
            content.AddChild(text);
            button.AddChild(content);
            // Tlačítko s vlastním obsahem neumí spočítat velikost z dětí (není to kontejner).
            // Velikost obsahu je známá až ve stromu scény (písmo, téma) – proto se nastaví
            // při každé změně jeho nejmenší velikosti, ne hned teď (vyšla by skoro nulová).
            content.MinimumSizeChanged += () => button.CustomMinimumSize = content.GetCombinedMinimumSize() + ProduceButtonPadding;

            updaters.Add(c =>
            {
                // Nedostatek surovin jen naznačíme (tlačítko zůstane funkční – hráč
                // dostane od simulace hlášku s důvodem).
                button.Modulate = new Color(1f, 1f, 1f, canAfford(c) ? 1f : UnaffordableAlpha);
            });
            return button;
        }

        /// <summary>Tooltip tlačítka výroby: název, cena s názvy surovin, čas a populace.</summary>
        private string ProduceTooltip(ProduceOption option)
        {
            var text = new StringBuilder(CostTooltip(Tr(option.Name), option.Cost));
            text.Append('\n').Append(Tr("Čas výroby")).Append(": ").Append(option.BuildSeconds.ToString(CultureInfo.InvariantCulture)).Append(" s");
            text.Append('\n').Append(Tr("Populace")).Append(": ").Append(option.Population.ToString(CultureInfo.InvariantCulture));
            return text.ToString();
        }

        /// <summary>Začátek tooltipu: název a cena s názvy surovin.</summary>
        private string CostTooltip(string name, IReadOnlyList<ResourceAmount> price)
        {
            var text = new StringBuilder(name);
            foreach (ResourceAmount amount in price)
            {
                text.Append('\n').Append(Tr(Session.Data.GetResource(amount.ResourceId).Name)).Append(": ")
                    .Append(amount.Amount.ToString(CultureInfo.InvariantCulture));
            }

            return text.ToString();
        }

        /// <summary>Slot fronty s jednotkou; klik = CancelProductionCommand (vrací 100 % ceny).</summary>
        private Button BuildQueueSlot(QueueSlotInfo slot)
        {
            Button button = IconButton(slot.Portrait, Tr(slot.UnitName) + "\n" + Tr("Kliknutím zrušíš výrobu (vrátí se celá cena)."));
            int itemId = slot.ItemId;
            button.Pressed += () =>
            {
                if (Selection.Kind == SelectionKind.OwnBuilding)
                {
                    // Položka se určuje číslem, ne pořadím – v lockstepu se příkaz vykoná
                    // o krok později a první položka se mezitím mohla dokončit.
                    Session.Issue(new CancelProductionCommand(Player, Session.CommandTick, Selection.Single, itemId));
                }
            };
            return button;
        }

        /// <summary>Prázdný slot fronty (tmavý čtverec).</summary>
        private static Control EmptySlot()
        {
            var empty = new Panel { CustomMinimumSize = new Vector2(SmallPortraitSize, SmallPortraitSize), MouseFilter = MouseFilterEnum.Ignore };
            empty.AddThemeStyleboxOverride("panel", HudStyle.PanelStyle(0.4f));
            return empty;
        }

        // ------------------------------------------------------------------
        // Společné prvky
        // ------------------------------------------------------------------

        /// <summary>Řádek „pruh životů + text životy / maximum“ s barvou podle podílu.</summary>
        private void AddHealthRow(VBoxContainer parent, Func<SelectionPanelContent, (int Value, int Max)> read)
        {
            HBoxContainer row = Row(8);
            ProgressBar bar = HudStyle.CreateBar(StatBarWidth, StatBarHeight, HudStyle.ToColor(PanelFormat.HealthyColor));
            Label label = Text(string.Empty, HudStyle.SmallFontSize);
            row.AddChild(bar);
            row.AddChild(label);
            parent.AddChild(row);
            updaters.Add(c =>
            {
                (int value, int max) = read(c);
                float fraction = PanelFormat.Fraction(value, max);
                HudStyle.SetBar(bar, fraction, HudStyle.ToColor(PanelFormat.HealthColor(fraction)));
                label.Text = value.ToString(CultureInfo.InvariantCulture) + " / " + max.ToString(CultureInfo.InvariantCulture);
            });
        }

        /// <summary>Řádek „pruh + text hodnota / maximum“ v pevné barvě (mana).</summary>
        private void AddBarRow(VBoxContainer parent, Color color, Func<SelectionPanelContent, (int Value, int Max)> read)
        {
            HBoxContainer row = Row(8);
            ProgressBar bar = HudStyle.CreateBar(StatBarWidth, StatBarHeight, color);
            Label label = Text(string.Empty, HudStyle.SmallFontSize);
            row.AddChild(bar);
            row.AddChild(label);
            parent.AddChild(row);
            updaters.Add(c =>
            {
                (int value, int max) = read(c);
                HudStyle.SetBar(bar, PanelFormat.Fraction(value, max), color);
                label.Text = value.ToString(CultureInfo.InvariantCulture) + " / " + max.ToString(CultureInfo.InvariantCulture);
            });
        }

        /// <summary>
        /// Tlačítko s malým portrétem (mřížka, fronta). První dítě je svislý kontejner,
        /// do kterého jde přidat pruh pod portrét.
        /// </summary>
        private static Button IconButton(Portrait portrait, string tooltip)
        {
            var button = new Button { FocusMode = FocusModeEnum.None, TooltipText = tooltip, Flat = true };
            VBoxContainer stack = Column(2);
            stack.AddChild(HudStyle.CreatePortrait(portrait, SmallPortraitSize));
            button.AddChild(stack);
            stack.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            button.CustomMinimumSize = new Vector2(SmallPortraitSize, SmallPortraitSize + SmallBarHeight + 2);
            return button;
        }

        /// <summary>Popisek s textem a velikostí písma.</summary>
        private static Label Text(string text, int fontSize)
        {
            Label label = HudStyle.CreateLabel(fontSize);
            label.Text = text;
            return label;
        }

        /// <summary>Vodorovný kontejner, který propouští myš.</summary>
        private static HBoxContainer Row(int separation)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", separation);
            return row;
        }

        /// <summary>Svislý kontejner, který propouští myš.</summary>
        private static VBoxContainer Column(int separation)
        {
            var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            column.AddThemeConstantOverride("separation", separation);
            return column;
        }
    }
}
