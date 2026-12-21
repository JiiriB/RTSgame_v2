using System.Collections.Generic;
using System.Globalization;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Obsah horní lišty surovin (úkol 6.3), bez Godotu: sloty surovin hráče
    /// v pořadí jeho rasy a stav populace. Uzel <c>Hud</c> z toho jen kreslí.
    /// </summary>
    /// <remarks>
    /// Vše se jen ČTE ze stavu simulace (<see cref="World.GetResources"/>,
    /// <see cref="World.GetPopulation"/>, <see cref="World.PopulationLimit"/>).
    /// Lišta nesmí předpokládat pevný seznam surovin – sadu i pořadí slotů určuje
    /// rasa (CLAUDE.md, „Suroviny“), proto se sloty berou z <see cref="PlayerResources.ResourceIds"/>.
    /// </remarks>
    public static class ResourceBar
    {
        /// <summary>Bílá – populace pod limitem.</summary>
        public static readonly RgbColor BelowLimitColor = new RgbColor(1f, 1f, 1f);

        /// <summary>Žlutá – populace přesně na limitu.</summary>
        public static readonly RgbColor AtLimitColor = new RgbColor(1f, 0.85f, 0.2f);

        /// <summary>Červená – populace nad limitem.</summary>
        public static readonly RgbColor OverLimitColor = new RgbColor(1f, 0.25f, 0.2f);

        /// <summary>
        /// Sloty surovin hráče <paramref name="playerId"/> v pořadí jeho rasy
        /// (= pořadí slotů HUD), s množstvím a ikonou z <c>resources.json</c>.
        /// </summary>
        public static List<ResourceSlot> Slots(World world, GameData data, int playerId)
        {
            PlayerResources resources = world.GetResources(playerId);
            var slots = new List<ResourceSlot>(resources.ResourceIds.Count);
            for (int i = 0; i < resources.ResourceIds.Count; i++)
            {
                ResourceDef definition = data.GetResource(resources.ResourceIds[i]);
                slots.Add(new ResourceSlot(definition.Id, definition.Name, definition.Icon, resources.Amounts[i]));
            }

            return slots;
        }

        /// <summary>
        /// Zařadí populaci vůči limitu: menší = <see cref="PopulationState.BelowLimit"/>,
        /// rovná = <see cref="PopulationState.AtLimit"/>, větší = <see cref="PopulationState.OverLimit"/>.
        /// </summary>
        public static PopulationState Classify(int population, int limit)
        {
            if (population < limit)
            {
                return PopulationState.BelowLimit;
            }

            return population == limit ? PopulationState.AtLimit : PopulationState.OverLimit;
        }

        /// <summary>Barva textu populace pro daný stav (bílá / žlutá / červená).</summary>
        public static RgbColor ColorOf(PopulationState state) => state switch
        {
            PopulationState.AtLimit => AtLimitColor,
            PopulationState.OverLimit => OverLimitColor,
            _ => BelowLimitColor,
        };

        /// <summary>Text populace „aktuální / limit“, např. „12 / 200“.</summary>
        public static string PopulationText(int population, int limit) => population.ToString(CultureInfo.InvariantCulture) + " / " + limit.ToString(CultureInfo.InvariantCulture);
    }
}
