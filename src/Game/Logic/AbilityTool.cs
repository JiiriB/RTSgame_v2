using System.Collections.Generic;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Pomocník sesílání schopností z ovládání (úkol 6.4): která aktivní schopnost patří
    /// ke které klávese (Q, W, E, R) a kdo ji sešle.
    /// </summary>
    /// <remarks>
    /// Klávesy dostávají jen AKTIVNÍ schopnosti v pořadí z dat: pasivní schopnost a aura
    /// působí samy, takže by klávesa u nich nic nedělala. Panel i klávesa se ptají tady –
    /// písmeno na ikoně proto vždy odpovídá tomu, co klávesa udělá.
    /// </remarks>
    public static class AbilityTool
    {
        /// <summary>Popisky kláves; jejich počet = kolik schopností jde seslat klávesou.</summary>
        public static readonly IReadOnlyList<string> Hotkeys = new[] { "Q", "W", "E", "R" };

        /// <summary>Hodnota „schopnost klávesu nemá“ (pasivní, aura, pátá a další).</summary>
        public const int NoSlot = -1;

        /// <summary>Pořadí schopnosti <paramref name="abilityIndex"/> mezi aktivními, nebo <see cref="NoSlot"/>.</summary>
        public static int SlotOf(UnitDef type, int abilityIndex)
        {
            if (type.AbilityDefs[abilityIndex].Type != AbilityType.Active)
            {
                return NoSlot;
            }

            int slot = 0;
            for (int i = 0; i < abilityIndex; i++)
            {
                slot += type.AbilityDefs[i].Type == AbilityType.Active ? 1 : 0;
            }

            return slot < Hotkeys.Count ? slot : NoSlot;
        }

        /// <summary>Aktivní schopnost na klávese <paramref name="slot"/>, nebo null.</summary>
        public static AbilityDef? InSlot(UnitDef type, int slot)
        {
            for (int i = 0; i < type.AbilityDefs.Count; i++)
            {
                if (slot >= 0 && SlotOf(type, i) == slot)
                {
                    return type.AbilityDefs[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Kdo sešle: právě jedna vybraná vlastní jednotka (rozhodnutí 5.2: příkaz sesílá
        /// jedna jednotka). U víc vybraných panel schopnosti neukazuje, proto null.
        /// </summary>
        public static Entity? CasterOf(World world, int playerId, Selection selection)
        {
            return selection.Kind == SelectionKind.OwnUnits && selection.Units.Count == 1
                && world.TryGetEntity(selection.Units[0], out Entity? unit) && unit.OwnerId == playerId && unit.UnitType != null
                ? unit
                : null;
        }
    }
}
