using System;

namespace Rts.Sim.Core
{
    /// <summary>
    /// Identifikátor entity (jednotky, budovy, ložiska). Obal kolem <c>int</c>,
    /// aby se ID nedalo omylem zaměnit s jiným číslem (počtem, PlayerId, indexem).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Entity se na sebe odkazují VÝHRADNĚ přes <see cref="EntityId"/>, nikdy
    /// přímým odkazem na objekt (CLAUDE.md, sekce 2). Důvody:
    /// stav jde uložit jako čistá data (snapshot), mrtvá jednotka nezůstane
    /// „viset“ v paměti přes cizí odkaz a cíl útoku se po načtení hry
    /// triviálně obnoví.
    /// </para>
    /// <para>
    /// DETERMINISMUS: ID se přidělují vzestupně (1, 2, 3, …) a nikdy se znovu
    /// nepoužijí. Entity se zpracovávají v pořadí ID – na všech počítačích stejně.
    /// </para>
    /// </remarks>
    public readonly struct EntityId : IEquatable<EntityId>, IComparable<EntityId>
    {
        /// <summary>
        /// „Žádná entita“ (hodnota 0). Platná ID začínají od 1, takže výchozí
        /// hodnota struktury (<c>default(EntityId)</c>) znamená „nic“ – např.
        /// jednotka bez cíle útoku.
        /// </summary>
        public static readonly EntityId None = new EntityId(0);

        /// <summary>Číselná hodnota ID. 0 = <see cref="None"/>.</summary>
        public readonly int Value;

        /// <summary>Vytvoří ID z číselné hodnoty (pro svět a načítání snapshotu).</summary>
        public EntityId(int value)
        {
            Value = value;
        }

        /// <summary>True, pokud ID odkazuje na nějakou entitu (není <see cref="None"/>).</summary>
        public bool IsValid => Value != 0;

        /// <summary>Porovnání rovnosti.</summary>
        public static bool operator ==(EntityId a, EntityId b) => a.Value == b.Value;

        /// <summary>Porovnání nerovnosti.</summary>
        public static bool operator !=(EntityId a, EntityId b) => a.Value != b.Value;

        /// <summary>Menší než (starší entita má menší ID).</summary>
        public static bool operator <(EntityId a, EntityId b) => a.Value < b.Value;

        /// <summary>Větší než.</summary>
        public static bool operator >(EntityId a, EntityId b) => a.Value > b.Value;

        /// <summary>Vrací true, pokud obě ID mají stejnou hodnotu.</summary>
        public bool Equals(EntityId other) => Value == other.Value;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is EntityId other && Equals(other);

        /// <summary>
        /// Hash kód pro slovníky. DETERMINISMUS: <c>int.GetHashCode</c> vrací
        /// přímo hodnotu, na všech počítačích stejně. (Slovník se ale stejně
        /// používá jen k vyhledávání, nikdy k iteraci – viz <c>World</c>.)
        /// </summary>
        public override int GetHashCode() => Value;

        /// <summary>
        /// Porovná ID: záporné = menší, 0 = rovno, kladné = větší.
        /// Umožňuje řadit entity podle ID.
        /// </summary>
        public int CompareTo(EntityId other) => Value.CompareTo(other.Value);

        /// <summary>Textová podoba pro ladění, např. „#42“.</summary>
        public override string ToString() => "#" + Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
