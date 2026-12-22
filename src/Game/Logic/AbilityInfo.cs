using Rts.Sim.Data;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Ikona schopnosti v panelu jednotky (úkol 6.4): název, popis do tooltipu
    /// a stav cooldownu.
    /// </summary>
    public sealed class AbilityInfo
    {
        /// <summary>Id schopnosti.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Název z dat (klíč překladu).</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Popis z dat (klíč překladu) – tooltip.</summary>
        public string Description { get; init; } = string.Empty;

        /// <summary>Druh schopnosti (aktivní / pasivní / aura).</summary>
        public AbilityType Type { get; init; }

        /// <summary>Cena v maně (0 = zdarma).</summary>
        public int ManaCost { get; init; }

        /// <summary>Cooldown z dat (kroky); 0 = bez cooldownu.</summary>
        public int CooldownTicks { get; init; }

        /// <summary>Kolik kroků zbývá do připravenosti (0 = připravená).</summary>
        public int CooldownLeftTicks { get; init; }

        /// <summary>Zástupná ikona.</summary>
        public Portrait Icon { get; init; }

        /// <summary>Klávesa schopnosti (<see cref="AbilityTool.Hotkeys"/>), nebo <see cref="AbilityTool.NoSlot"/>.</summary>
        public int Slot { get; init; } = AbilityTool.NoSlot;

        /// <summary>Je schopnost právě na cooldownu?</summary>
        public bool IsCoolingDown => CooldownLeftTicks > 0;

        /// <summary>
        /// Zbývající podíl cooldownu 0–1 (1 = právě seslaná) – výška tmavého překryvu ikony.
        /// </summary>
        public float CooldownFraction => CooldownTicks <= 0 ? 0f : (float)CooldownLeftTicks / CooldownTicks;
    }
}
