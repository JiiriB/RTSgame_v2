using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Tools.DataReport
{
    /// <summary>
    /// Sestaví přehled herních dat jako tabulky v Markdownu. Hodnoty „za krok“
    /// a časy v krocích převádí na sekundy – čísla se tak čtou jako ve hře.
    /// </summary>
    internal static class MarkdownReport
    {
        /// <summary>Sestaví celý přehled: suroviny, souboj, jednotky, budovy.</summary>
        public static string Build(GameData data)
        {
            var text = new StringBuilder();
            text.AppendLine("Časy v sekundách, rychlosti a regenerace za sekundu (" + Simulation.TicksPerSecond + " kroků = 1 s).");
            text.AppendLine();
            AppendCombat(text, data);
            AppendUnits(text, data);
            AppendBuildings(text, data);
            return text.ToString();
        }

        private static void AppendCombat(StringBuilder text, GameData data)
        {
            text.AppendLine("### Násobitele poškození (útok × brnění, %)");
            text.AppendLine();
            var header = new List<string> { "Útok \\ Brnění" };
            foreach (CombatTypeDef armor in data.Combat.ArmorTypes)
            {
                header.Add(armor.Name + " (" + armor.Id + ")");
            }

            AppendRow(text, header);
            AppendSeparator(text, header.Count);
            foreach (CombatTypeDef attack in data.Combat.AttackTypes)
            {
                var row = new List<string> { attack.Name + " (" + attack.Id + ")" };
                foreach (CombatTypeDef armor in data.Combat.ArmorTypes)
                {
                    row.Add(data.Combat.GetMultiplierPercent(attack.Id, armor.Id).ToString(CultureInfo.InvariantCulture));
                }

                AppendRow(text, row);
            }

            text.AppendLine();
            text.AppendLine("Minimální poškození: " + data.Combat.MinimumDamage);
            text.AppendLine();
        }

        private static void AppendUnits(StringBuilder text, GameData data)
        {
            text.AppendLine("### Jednotky");
            text.AppendLine();
            string[] header =
            {
                "Jednotka", "Role", "Cena", "Výroba", "Pop", "HP", "Regen/s", "Brnění",
                "Poškození", "Dosah", "Cooldown", "DPS", "Pohyb", "Rychlost/s", "Poloměr", "Vidění", "Těžba/s", "Nosnost",
            };
            AppendRow(text, header);
            AppendSeparator(text, header.Length);

            foreach (RaceDef race in data.Races)
            {
                foreach (UnitDef unit in data.GetUnitsOfRace(race.Id))
                {
                    bool builder = unit.Role == UnitRole.Builder;
                    AppendRow(text, new[]
                    {
                        unit.Name + " `" + unit.Id + "`",
                        RoleName(unit.Role),
                        FormatCost(data, unit.Cost),
                        Seconds(unit.BuildTime),
                        Number(unit.Population),
                        Number(unit.MaxHp),
                        Format(unit.HpRegen * Simulation.TicksPerSecond),
                        unit.Armor + " " + unit.ArmorType,
                        unit.Damage + " " + unit.DamageType,
                        Format(unit.AttackRange),
                        Seconds(unit.AttackCooldown),
                        Format(Fix.FromInt(unit.Damage * Simulation.TicksPerSecond) / unit.AttackCooldown),
                        unit.MovementType,
                        Format(unit.MoveSpeed * Simulation.TicksPerSecond),
                        Format(unit.CollisionRadius),
                        Format(unit.SightRange),
                        builder ? Format(unit.GatherRate * Simulation.TicksPerSecond) : "–",
                        builder ? Number(unit.CarryCapacity) : "–",
                    });
                }
            }

            text.AppendLine();
        }

        private static void AppendBuildings(StringBuilder text, GameData data)
        {
            text.AppendLine("### Budovy");
            text.AppendLine();
            string[] header = { "Budova", "Cena", "Stavba", "HP", "Brnění", "Velikost", "Vyrábí", "Sklad", "+Pop", "Vidění" };
            AppendRow(text, header);
            AppendSeparator(text, header.Length);

            foreach (BuildingDef building in data.Buildings)
            {
                AppendRow(text, new[]
                {
                    building.Name + " `" + building.Id + "`",
                    FormatCost(data, building.Cost),
                    Seconds(building.BuildTime),
                    Number(building.MaxHp),
                    building.Armor + " " + building.ArmorType,
                    building.Width + "×" + building.Height,
                    string.Join(", ", building.Produces),
                    building.IsResourceDropOff ? string.Join(", ", building.Accepts) : "ne",
                    Number(building.PopulationProvided),
                    Format(building.SightRange),
                });
            }
        }

        /// <summary>Cena v pořadí surovin z resources.json, např. „120 Bohatství, 40 Dřevo“.</summary>
        private static string FormatCost(GameData data, IReadOnlyList<ResourceAmount> cost)
        {
            var parts = new List<string>();
            foreach (ResourceDef resource in data.Resources)
            {
                foreach (ResourceAmount item in cost)
                {
                    if (item.ResourceId == resource.Id)
                    {
                        parts.Add(item.Amount + " " + resource.Name);
                    }
                }
            }

            return parts.Count == 0 ? "zdarma" : string.Join(", ", parts);
        }

        private static string RoleName(UnitRole role)
        {
            switch (role)
            {
                case UnitRole.Builder: return "stavitel";
                case UnitRole.Melee: return "zblízka";
                default: return "na dálku";
            }
        }

        /// <summary>Kroky → sekundy s jedním desetinným místem, celočíselně (např. 15 → „1,5 s“).</summary>
        private static string Seconds(int ticks)
        {
            int whole = ticks / Simulation.TicksPerSecond;
            int tenths = ticks % Simulation.TicksPerSecond;
            return tenths == 0 ? whole + " s" : whole + "," + tenths + " s";
        }

        /// <summary>Fix bez zbytečných nul: „0.300“ → „0,3“, „7.000“ → „7“.</summary>
        private static string Format(Fix value)
        {
            string text = value.ToString().TrimEnd('0').TrimEnd('.');
            return text.Replace('.', ',');
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static void AppendRow(StringBuilder text, IReadOnlyList<string> cells)
        {
            text.Append("| ").Append(string.Join(" | ", cells)).AppendLine(" |");
        }

        private static void AppendSeparator(StringBuilder text, int columns)
        {
            text.Append('|');
            for (int i = 0; i < columns; i++)
            {
                text.Append("---|");
            }

            text.AppendLine();
        }
    }
}
