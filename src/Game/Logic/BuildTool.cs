using System;
using System.Collections.Generic;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Pomocník režimu stavby (úkol 6.2): kterou budovu klávesa „stavba“ staví
    /// a kde leží budova pod kurzorem.
    /// </summary>
    public static class BuildTool
    {
        /// <summary>
        /// Budova pro klávesovou zkratku stavby (B): první budova ze <c>can_build</c> vybraných
        /// stavitelů, která není hlavní budovou jejich rasy.
        /// </summary>
        /// <remarks>
        /// Zkratka vedle plné nabídky staveb v panelu (<see cref="Options"/>). Výběr podle dat (ne podle id „…_barracks“) – kód nesmí
        /// znát konkrétní budovy.
        /// </remarks>
        /// <returns>Typ budovy, nebo null, když ve výběru není stavitel, který by ji uměl.</returns>
        public static BuildingDef? BarracksFor(World world, GameData data, IReadOnlyList<Entity> units)
        {
            foreach (Entity unit in units)
            {
                if (unit.Constructor == null)
                {
                    continue;
                }

                string mainBuilding = data.GetRace(world.GetRace(unit.OwnerId)).MainBuilding;
                foreach (string id in unit.Constructor.CanBuild)
                {
                    if (!string.Equals(id, mainBuilding, StringComparison.Ordinal))
                    {
                        return data.GetBuilding(id);
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// Nabídka staveb pro panel výběru (úkol 6.4): co umí postavit aspoň jeden
        /// z vybraných stavitelů, v pořadí z dat a bez opakování.
        /// </summary>
        public static List<BuildOption> Options(World world, GameData data, IReadOnlyList<Entity> units)
        {
            var options = new List<BuildOption>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            string? shortcut = BarracksFor(world, data, units)?.Id;
            foreach (Entity unit in units)
            {
                if (unit.Constructor == null)
                {
                    continue;
                }

                foreach (string id in unit.Constructor.CanBuild)
                {
                    if (seen.Add(id))
                    {
                        BuildingDef type = data.GetBuilding(id);
                        options.Add(Describe(type, unit.OwnerId, world.GetResources(unit.OwnerId).CanAfford(type.Cost), id == shortcut));
                    }
                }
            }

            return options;
        }

        /// <summary>Položka nabídky pro typ budovy.</summary>
        public static BuildOption Describe(BuildingDef type, int ownerId, bool canAfford, bool hasShortcut) => new BuildOption
        {
            BuildingId = type.Id,
            Name = type.Name,
            Portrait = Portrait.ForBuilding(type, ownerId),
            Cost = type.Cost,
            BuildSeconds = PanelFormat.CeilSeconds(type.BuildTime),
            CanAfford = canAfford,
            HasShortcut = hasShortcut,
        };

        /// <summary>
        /// Levý horní roh budovy tak, aby její střed byl co nejblíž kurzoru
        /// (u lichého rozměru je kurzor nad prostřední dlaždicí, u sudého u nejbližšího rohu).
        /// </summary>
        /// <param name="x">X kurzoru na zemi v dlaždicích.</param>
        /// <param name="z">Z (= simulační Y) kurzoru na zemi.</param>
        /// <param name="width">Šířka budovy v dlaždicích.</param>
        /// <param name="height">Výška (hloubka) budovy v dlaždicích.</param>
        public static TileCoord OriginUnderCursor(float x, float z, int width, int height)
            => new TileCoord((int)MathF.Floor(x - (width / 2f) + 0.5f), (int)MathF.Floor(z - (height / 2f) + 0.5f));
    }
}
