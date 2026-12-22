using System.Collections.Generic;
using System.Text;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Sestaví obsah spodního panelu (úkol 6.4) z výběru a stavu simulace, bez Godotu:
    /// jedna jednotka = podrobnosti, víc jednotek = mřížka ikon, budova = životy,
    /// stav stavby a u vlastní hotové budovy fronta výroby s tlačítky.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Panel stav jen ČTE (CLAUDE.md, sekce 2). Výroba a rušení fronty jdou
    /// z tlačítek jako Commandy – rozhoduje simulace, panel jen nabízí.
    /// </para>
    /// <para>
    /// Mlha války: panel nesmí prozradit víc, než tým ví. Cizí jednotka se popíše,
    /// jen když ji pohled vidí; u nepřátelské budovy v mlze (naposledy viděný stav)
    /// panel ukáže jen název – ne životy, průběh stavby ani frontu
    /// (<see cref="ViewerPerspective.KnowsBuildingLive"/>). Frontu a tlačítka výroby
    /// má jen VLASTNÍ budova.
    /// </para>
    /// </remarks>
    public static class SelectionPanelBuilder
    {
        /// <summary>Nejvýš tolik ikon v mřížce víc jednotek; další jen „+N“.</summary>
        public const int MaxGridEntries = 48;

        /// <summary>Totéž, když vedle mřížky stojí nabídka staveb (mřížka je užší).</summary>
        public const int MaxGridEntriesWithBuildMenu = 35;

        /// <summary>Popíše výběr <paramref name="selection"/> z pohledu <paramref name="viewer"/>.</summary>
        public static SelectionPanelContent Describe(World world, GameData data, ViewerPerspective viewer, Selection selection)
        {
            switch (selection.Kind)
            {
                case SelectionKind.OwnUnits:
                    return DescribeUnits(world, data, selection.LiveUnits(world));
                case SelectionKind.OwnBuilding:
                case SelectionKind.Foreign:
                    return DescribeSingle(world, data, viewer, selection);
                default:
                    return SelectionPanelContent.Empty;
            }
        }

        /// <summary>Vlastní jednotky: jedna = podrobnosti, víc = mřížka.</summary>
        private static SelectionPanelContent DescribeUnits(World world, GameData data, List<Entity> units)
        {
            if (units.Count == 0)
            {
                return SelectionPanelContent.Empty;
            }

            List<BuildOption> build = BuildTool.Options(world, data, units);
            if (units.Count == 1)
            {
                return SingleUnit(world, data, units[0], own: true, build);
            }

            int limit = build.Count > 0 ? MaxGridEntriesWithBuildMenu : MaxGridEntries;
            var grid = new List<UnitGridEntry>(System.Math.Min(units.Count, limit));
            var key = new StringBuilder("grid").Append(BuildKey(build));
            for (int i = 0; i < units.Count && i < limit; i++)
            {
                Entity unit = units[i];
                UnitPanelInfo info = DescribeUnit(world, data, unit);
                grid.Add(new UnitGridEntry(unit.Id, info.Name, info.Portrait, PanelFormat.Fraction(info.Hp, info.MaxHp)));
                key.Append(':').Append(unit.Id.Value);
            }

            return new SelectionPanelContent
            {
                Kind = SelectionPanelKind.UnitGrid,
                Grid = grid,
                GridOverflow = System.Math.Max(0, units.Count - limit),
                BuildOptions = build,
                LayoutKey = key.ToString(),
            };
        }

        /// <summary>Jeden vybraný objekt (vlastní budova, cizí jednotka nebo budova).</summary>
        private static SelectionPanelContent DescribeSingle(World world, GameData data, ViewerPerspective viewer, Selection selection)
        {
            if (world.TryGetEntity(selection.Single, out Entity? unit))
            {
                // Cizí jednotku v mlze nepopisujeme (výběr ji po kroku i tak zapomene).
                return viewer.IsUnitVisible(world, unit) ? SingleUnit(world, data, unit, own: false, new List<BuildOption>()) : SelectionPanelContent.Empty;
            }

            BuildingPanelInfo? building = DescribeBuilding(world, data, viewer, selection);
            if (building == null)
            {
                return SelectionPanelContent.Empty;
            }

            var key = new StringBuilder("building:").Append(building.Id.Value)
                .Append(':').Append(building.IsLive).Append(':').Append(building.State)
                .Append(':').Append(building.Options.Count);
            foreach (QueueSlotInfo slot in building.Queue)
            {
                key.Append(':').Append(slot.ItemId);
            }

            return new SelectionPanelContent { Kind = SelectionPanelKind.Building, Building = building, LayoutKey = key.ToString() };
        }

        /// <summary>Část klíče rozložení pro nabídku staveb (jiná nabídka = jiná tlačítka).</summary>
        private static string BuildKey(List<BuildOption> build)
        {
            var key = new StringBuilder();
            foreach (BuildOption option in build)
            {
                key.Append("/").Append(option.BuildingId);
            }

            return key.ToString();
        }

        /// <summary>Obsah panelu s jednou jednotkou.</summary>
        private static SelectionPanelContent SingleUnit(World world, GameData data, Entity unit, bool own, List<BuildOption> build)
        {
            UnitPanelInfo info = DescribeUnit(world, data, unit, own);
            return new SelectionPanelContent
            {
                Kind = SelectionPanelKind.SingleUnit,
                Unit = info,
                BuildOptions = build,
                LayoutKey = "unit:" + unit.Id.Value + ":" + info.Abilities.Count + ":" + (info.MaxMana > 0) + ":" + own + BuildKey(build),
            };
        }

        /// <summary>Podrobnosti jednotky ze stavu (životy, mana, cooldowny) a z dat typu.</summary>
        public static UnitPanelInfo DescribeUnit(World world, GameData data, Entity unit, bool own = false)
        {
            UnitDef? type = unit.UnitType;
            Combatant? combatant = unit.Combatant;
            if (type == null)
            {
                // Jednotka bez typu (jen testy pohybu) – bez statistik.
                return new UnitPanelInfo
                {
                    Id = unit.Id,
                    OwnerId = unit.OwnerId,
                    Name = "Jednotka",
                    Portrait = new Portrait(PlayerPalette.Neutral, PlayerPalette.Get(unit.OwnerId), "?"),
                };
            }

            var abilities = new List<AbilityInfo>(type.AbilityDefs.Count);
            for (int i = 0; i < type.AbilityDefs.Count; i++)
            {
                AbilityDef ability = type.AbilityDefs[i];
                int left = combatant != null && i < combatant.AbilityCooldowns.Count ? combatant.AbilityCooldowns[i] : 0;
                abilities.Add(new AbilityInfo
                {
                    Id = ability.Id,
                    Name = ability.Name,
                    Description = ability.Description,
                    Type = ability.Type,
                    ManaCost = ability.ManaCost,
                    CooldownTicks = ability.Cooldown,
                    CooldownLeftTicks = left,
                    Icon = Portrait.ForAbility(ability),
                    Slot = AbilityTool.SlotOf(type, i),
                });
            }

            return new UnitPanelInfo
            {
                Id = unit.Id,
                OwnerId = unit.OwnerId,
                IsOwn = own,
                Name = type.Name,
                Portrait = Portrait.ForUnit(type, unit.OwnerId),
                Hp = combatant != null ? PanelFormat.CeilHp(combatant.Hp) : type.MaxHp,
                MaxHp = type.MaxHp,
                Mana = combatant != null ? combatant.Mana.FloorToInt() : 0,
                MaxMana = type.MaxMana,
                Armor = type.Armor,
                ArmorTypeName = TypeName(data.Combat.ArmorTypes, type.ArmorType),
                Damage = type.Damage,
                DamageTypeName = TypeName(data.Combat.AttackTypes, type.DamageType),
                RangeText = PanelFormat.Decimal(type.AttackRange),
                SpeedText = PanelFormat.SpeedPerSecond(type.MoveSpeed),
                Abilities = abilities,
            };
        }

        /// <summary>
        /// Budova z výběru: skutečná (je-li ji pohled schopen znát naživo), jinak
        /// naposledy viděná ze znalosti týmu; nic, pokud o ní tým neví.
        /// </summary>
        private static BuildingPanelInfo? DescribeBuilding(World world, GameData data, ViewerPerspective viewer, Selection selection)
        {
            int player = viewer.LocalPlayerId;
            if (world.TryGetBuilding(selection.Single, out Building? real) && viewer.KnowsBuildingLive(world, real))
            {
                return LiveBuilding(world, data, real, viewer);
            }

            // Naposledy viděný stav: typ a vlastník ze znalosti týmu (budova mohla být
            // mezitím zničená nebo dostavěná – to tým neví).
            if (viewer.ShowsEverything)
            {
                return null;
            }

            KnownObject? known = world.Fog.GetKnowledge(viewer.FogTeam).Find(selection.Single);
            if (known == null || known.BuildingType == null)
            {
                return null;
            }

            return new BuildingPanelInfo
            {
                Id = known.Id,
                OwnerId = known.OwnerId,
                Name = known.BuildingType.Name,
                Portrait = Portrait.ForBuilding(known.BuildingType, known.OwnerId),
                IsOwn = known.OwnerId == player,
                IsLive = false,
                State = BuildingState.Complete,
                Armor = known.BuildingType.Armor,
                ArmorTypeName = TypeName(data.Combat.ArmorTypes, known.BuildingType.ArmorType),
            };
        }

        /// <summary>Budova, jejíž aktuální stav tým zná.</summary>
        private static BuildingPanelInfo LiveBuilding(World world, GameData data, Building building, ViewerPerspective viewer)
        {
            int player = viewer.LocalPlayerId;
            bool own = building.OwnerId == player;
            var queue = new List<QueueSlotInfo>();
            var options = new List<ProduceOption>();
            if (own && building.IsComplete)
            {
                for (int i = 0; i < building.ProductionQueue.Count; i++)
                {
                    ProductionItem item = building.ProductionQueue[i];
                    float progress = i == 0 ? PanelFormat.Fraction(building.ProductionProgress, item.UnitType.BuildTime) : 0f;
                    queue.Add(new QueueSlotInfo(item.Id, item.UnitType.Name, Portrait.ForUnit(item.UnitType, player), progress));
                }

                PlayerResources resources = world.GetResources(player);
                foreach (string unitId in building.Type.Produces)
                {
                    UnitDef unit = data.GetUnit(unitId);
                    options.Add(new ProduceOption
                    {
                        UnitId = unit.Id,
                        Name = unit.Name,
                        Portrait = Portrait.ForUnit(unit, player),
                        Cost = unit.Cost,
                        BuildSeconds = PanelFormat.CeilSeconds(unit.BuildTime),
                        Population = unit.Population,
                        CanAfford = resources.CanAfford(unit.Cost),
                    });
                }
            }

            return new BuildingPanelInfo
            {
                Id = building.Id,
                OwnerId = building.OwnerId,
                Name = building.Type.Name,
                Portrait = Portrait.ForBuilding(building.Type, building.OwnerId),
                IsOwn = own,
                IsLive = true,
                State = building.State,
                ConstructionPercent = StaticObjectCollector.ProgressPercent(building),
                // Životy rozestavěné budovy rostou s prací (5.1): ukazujeme je vůči
                // PLNÝM max_hp, aby bylo vidět, jak budova „sílí“.
                Hp = System.Math.Max(0, building.GetHp(data.Combat)),
                MaxHp = building.Type.MaxHp,
                Armor = building.Type.Armor,
                ArmorTypeName = TypeName(data.Combat.ArmorTypes, building.Type.ArmorType),
                Queue = queue,
                QueueLimit = world.ProductionQueueLimit,
                Hold = own ? building.Hold : ProductionHold.None,
                Options = options,
                Rally = RallyPointInfo.Of(world, viewer, building.Id),
            };
        }

        /// <summary>Název typu útoku / brnění z <c>combat.json</c>; neznámé id vrátí samo sebe.</summary>
        private static string TypeName(IReadOnlyList<CombatTypeDef> types, string id)
        {
            foreach (CombatTypeDef type in types)
            {
                if (type.Id == id)
                {
                    return type.Name;
                }
            }

            return id;
        }
    }
}
