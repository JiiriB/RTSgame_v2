using System.Collections.Generic;
using Rts.Sim.Core;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Údaje jedné vybrané jednotky pro spodní panel (úkol 6.4). Texty jsou české
    /// klíče překladu (názvy z dat), čísla jsou už převedená pro zobrazení.
    /// </summary>
    public sealed class UnitPanelInfo
    {
        /// <summary>Jednotka.</summary>
        public EntityId Id { get; init; }

        /// <summary>Vlastník.</summary>
        public int OwnerId { get; init; }

        /// <summary>Patří místnímu hráči? Jen pak jde ikonou seslat schopnost.</summary>
        public bool IsOwn { get; init; }

        /// <summary>Název typu (klíč překladu).</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Zástupný portrét.</summary>
        public Portrait Portrait { get; init; }

        /// <summary>Životy (celé číslo, zaokrouhleno nahoru – živá jednotka nemá 0).</summary>
        public int Hp { get; init; }

        /// <summary>Maximum životů.</summary>
        public int MaxHp { get; init; }

        /// <summary>Mana (zaokrouhleno dolů – jako při kontrole ceny seslání).</summary>
        public int Mana { get; init; }

        /// <summary>Maximum many (0 = jednotka manu nemá a pruh se nekreslí).</summary>
        public int MaxMana { get; init; }

        /// <summary>Hodnota brnění.</summary>
        public int Armor { get; init; }

        /// <summary>Název typu brnění z <c>combat.json</c> (klíč překladu).</summary>
        public string ArmorTypeName { get; init; } = string.Empty;

        /// <summary>Poškození útoku (0 = jednotka neútočí).</summary>
        public int Damage { get; init; }

        /// <summary>Název typu útoku z <c>combat.json</c> (klíč překladu).</summary>
        public string DamageTypeName { get; init; } = string.Empty;

        /// <summary>Dosah útoku v dlaždicích, text („7“, „1,5“).</summary>
        public string RangeText { get; init; } = string.Empty;

        /// <summary>Rychlost v dlaždicích za sekundu, text („3“, „2,5“).</summary>
        public string SpeedText { get; init; } = string.Empty;

        /// <summary>Schopnosti v pořadí z dat.</summary>
        public IReadOnlyList<AbilityInfo> Abilities { get; init; } = new List<AbilityInfo>();
    }
}
