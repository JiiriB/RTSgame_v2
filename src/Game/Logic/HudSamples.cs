using System;
using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Nejnáročnější možné obsahy panelu výběru pro všechny typy v datech – podklad
    /// kontroly HUD (<c>--hud-check</c>): vejde se do pevné velikosti panelu úplně vše?
    /// </summary>
    /// <remarks>
    /// Skutečný zápas většinu z nich na začátku neukáže (kasárna s plnou frontou,
    /// 200 vybraných jednotek, jednotka se schopnostmi). Ukázky se proto skládají
    /// přímo z dat a simulace se vůbec nedotknou. Nová jednotka s dlouhým názvem
    /// nebo drahou cenou se tak zkontroluje sama.
    /// </remarks>
    public static class HudSamples
    {
        /// <summary>Počet schopností ukázkové jednotky.</summary>
        private const int AbilityCount = 3;

        /// <summary>Ukázkový cooldown schopnosti a jeho zbytek (kroky).</summary>
        private const int SampleCooldown = 100;
        private const int SampleCooldownLeft = 60;

        /// <summary>Všechny ukázky s popisem.</summary>
        public static List<(string Name, SelectionPanelContent Content)> All(GameData data, int player, int queueLimit, int populationLimit)
        {
            var samples = new List<(string, SelectionPanelContent)>();
            foreach (UnitDef unit in data.Units)
            {
                samples.Add(("jednotka " + unit.Id, Unit(data, unit, player)));
            }

            foreach (int count in new[] { 2, SelectionPanelBuilder.MaxGridEntries, populationLimit })
            {
                samples.Add(("mřížka " + count, Grid(data.Units, player, count, SelectionPanelBuilder.MaxGridEntries, new List<BuildOption>())));
                foreach (UnitDef builder in data.Units)
                {
                    if (builder.CanBuild.Count > 0)
                    {
                        samples.Add(("mřížka se stavbami " + builder.Id + " " + count, Grid(data.Units, player, count, SelectionPanelBuilder.MaxGridEntriesWithBuildMenu, BuildMenu(data, builder, player))));
                    }
                }
            }

            foreach (BuildingDef building in data.Buildings)
            {
                foreach (ProductionHold hold in Enum.GetValues<ProductionHold>())
                {
                    samples.Add(("budova " + building.Id + " / " + hold, Building(data, building, player, BuildingState.Complete, hold, queueLimit, true)));
                }

                samples.Add(("základy " + building.Id, Building(data, building, player, BuildingState.Foundation, ProductionHold.None, queueLimit, true)));
                samples.Add(("v mlze " + building.Id, Building(data, building, player, BuildingState.Complete, ProductionHold.None, queueLimit, false)));
            }

            return samples;
        }

        /// <summary>Nabídka staveb stavitele; první budova s klávesovou zkratkou (delší text).</summary>
        private static List<BuildOption> BuildMenu(GameData data, UnitDef type, int player)
        {
            var options = new List<BuildOption>();
            foreach (string id in type.CanBuild)
            {
                options.Add(BuildTool.Describe(data.GetBuilding(id), player, canAfford: true, hasShortcut: options.Count == 0));
            }

            return options;
        }

        private static SelectionPanelContent Unit(GameData data, UnitDef type, int player)
        {
            var abilities = new List<AbilityInfo>();
            for (int i = 0; i < AbilityCount; i++)
            {
                abilities.Add(new AbilityInfo
                {
                    Id = "sample",
                    Name = "Ukázka",
                    CooldownTicks = SampleCooldown,
                    CooldownLeftTicks = SampleCooldownLeft,
                    Icon = new Portrait(Portrait.ActiveAbilityColor, PlayerPalette.Neutral, "Uk"),
                    Slot = i,
                });
            }

            return new SelectionPanelContent
            {
                Kind = SelectionPanelKind.SingleUnit,
                LayoutKey = "sample-unit:" + type.Id,
                BuildOptions = BuildMenu(data, type, player),
                Unit = new UnitPanelInfo
                {
                    IsOwn = true,
                    OwnerId = player,
                    Name = type.Name,
                    Portrait = Portrait.ForUnit(type, player),
                    Hp = type.MaxHp,
                    MaxHp = type.MaxHp,
                    Mana = 100,
                    MaxMana = 100,
                    Armor = type.Armor,
                    ArmorTypeName = Longest(data.Combat.ArmorTypes),
                    Damage = type.Damage,
                    DamageTypeName = Longest(data.Combat.AttackTypes),
                    RangeText = PanelFormat.Decimal(type.AttackRange),
                    SpeedText = PanelFormat.SpeedPerSecond(type.MoveSpeed),
                    Abilities = abilities,
                },
            };
        }

        private static SelectionPanelContent Grid(IReadOnlyList<UnitDef> types, int player, int count, int limit, List<BuildOption> build)
        {
            var grid = new List<UnitGridEntry>();
            for (int i = 0; i < Math.Min(count, limit); i++)
            {
                UnitDef type = types[i % types.Count];
                grid.Add(new UnitGridEntry(EntityId.None, type.Name, Portrait.ForUnit(type, player), 1f));
            }

            return new SelectionPanelContent
            {
                Kind = SelectionPanelKind.UnitGrid,
                LayoutKey = "sample-grid:" + count + ":" + (build.Count > 0 ? build[0].BuildingId : string.Empty),
                BuildOptions = build,
                Grid = grid,
                GridOverflow = count - grid.Count,
            };
        }

        private static SelectionPanelContent Building(GameData data, BuildingDef type, int player, BuildingState state, ProductionHold hold, int queueLimit, bool live)
        {
            var options = new List<ProduceOption>();
            var queue = new List<QueueSlotInfo>();
            if (live && state == BuildingState.Complete)
            {
                foreach (string id in type.Produces)
                {
                    UnitDef unit = data.GetUnit(id);
                    options.Add(new ProduceOption { UnitId = id, Name = unit.Name, Portrait = Portrait.ForUnit(unit, player), Cost = unit.Cost, CanAfford = true });
                }

                for (int i = 0; i < queueLimit && options.Count > 0; i++)
                {
                    ProduceOption option = options[i % options.Count];
                    queue.Add(new QueueSlotInfo(i, option.Name, option.Portrait, 0.5f));
                }
            }

            return new SelectionPanelContent
            {
                Kind = SelectionPanelKind.Building,
                LayoutKey = "sample-building:" + type.Id + ":" + state + ":" + hold + ":" + live,
                Building = new BuildingPanelInfo
                {
                    OwnerId = player,
                    Name = type.Name,
                    Portrait = Portrait.ForBuilding(type, player),
                    IsOwn = true,
                    IsLive = live,
                    State = state,
                    ConstructionPercent = 50,
                    Hp = type.MaxHp,
                    MaxHp = type.MaxHp,
                    Armor = type.Armor,
                    ArmorTypeName = Longest(data.Combat.ArmorTypes),
                    Queue = queue,
                    QueueLimit = queueLimit,
                    Hold = hold,
                    Options = options,
                    Rally = new RallyPointInfo { Kind = RallyKind.Friendly, TargetName = LongestUnitName(data) },
                },
            };
        }

        private static string LongestUnitName(GameData data)
        {
            string longest = string.Empty;
            foreach (UnitDef unit in data.Units)
            {
                longest = unit.Name.Length > longest.Length ? unit.Name : longest;
            }

            return longest;
        }

        /// <summary>Nejdelší název typu útoku / brnění – nejhorší případ šířky textu.</summary>
        private static string Longest(IReadOnlyList<CombatTypeDef> types)
        {
            string longest = string.Empty;
            foreach (CombatTypeDef type in types)
            {
                if (type.Name.Length > longest.Length)
                {
                    longest = type.Name;
                }
            }

            return longest;
        }
    }
}
