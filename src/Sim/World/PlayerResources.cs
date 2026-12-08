using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Zásoba surovin jednoho hráče: sada surovin jeho rasy (v pořadí slotů HUD)
    /// a kolik má od každé. Je to DYNAMICKÝ stav – patří do hashe i snapshotu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Kód nesmí předpokládat pevný seznam surovin (CLAUDE.md, „Suroviny“):
    /// sadu určuje rasa, proto si ji zásoba nese s sebou jako id. Hráč bez
    /// rasy (svět vytvořený bez nastavení zápasu, např. v testech pohybu)
    /// má prázdnou sadu.
    /// </para>
    /// <para>
    /// Částky jsou <c>int</c> a mění se jen celočíselně; přičítání je
    /// <c>checked</c> – přetečení je chyba v kódu, ne tichá změna stavu.
    /// </para>
    /// </remarks>
    public sealed class PlayerResources
    {
        /// <summary>Nejvíc surovin v sadě, které snapshot přijme (pojistka proti poškozenému souboru).</summary>
        private const int MaxSnapshotResources = 64;

        private readonly string[] resourceIds;
        private readonly int[] amounts;

        /// <summary>Vytvoří zásobu se sadou surovin a počátečními částkami (stejně dlouhé seznamy).</summary>
        internal PlayerResources(IReadOnlyList<string> resourceIds, IReadOnlyList<int> amounts)
        {
            if (resourceIds.Count != amounts.Count)
            {
                throw new ArgumentException("Sada surovin a částky musí mít stejnou délku.", nameof(amounts));
            }

            this.resourceIds = new string[resourceIds.Count];
            this.amounts = new int[amounts.Count];
            for (int i = 0; i < this.resourceIds.Length; i++)
            {
                if (amounts[i] < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(amounts), "Zásoba suroviny nesmí být záporná.");
                }

                this.resourceIds[i] = resourceIds[i];
                this.amounts[i] = amounts[i];
            }
        }

        /// <summary>Prázdná zásoba (hráč bez rasy).</summary>
        internal static PlayerResources Empty() => new PlayerResources(Array.Empty<string>(), Array.Empty<int>());

        /// <summary>Id surovin sady v pořadí slotů HUD.</summary>
        public IReadOnlyList<string> ResourceIds => resourceIds;

        /// <summary>Částky v pořadí <see cref="ResourceIds"/>.</summary>
        public IReadOnlyList<int> Amounts => amounts;

        /// <summary>True, pokud surovina patří do sady hráče.</summary>
        public bool Has(string resourceId) => IndexOf(resourceId) >= 0;

        /// <summary>Kolik má hráč suroviny <paramref name="resourceId"/>.</summary>
        /// <exception cref="ArgumentException">Když surovina není v sadě hráče.</exception>
        public int Get(string resourceId)
        {
            int index = IndexOf(resourceId);
            return index >= 0 ? amounts[index] : throw new ArgumentException("Surovina \"" + resourceId + "\" není v sadě hráče.", nameof(resourceId));
        }

        /// <summary>
        /// Přičte surovinu (donesení do skladu, úkol 4.2). Volá jen simulace.
        /// </summary>
        /// <exception cref="ArgumentException">Když surovina není v sadě hráče.</exception>
        internal void Add(string resourceId, int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), "Přičítá se jen nezáporné množství.");
            }

            int index = IndexOf(resourceId);
            if (index < 0)
            {
                throw new ArgumentException("Surovina \"" + resourceId + "\" není v sadě hráče.", nameof(resourceId));
            }

            amounts[index] = checked(amounts[index] + amount);
        }

        /// <summary>
        /// Má hráč na cenu <paramref name="cost"/>? Surovina, která není v sadě
        /// hráče, se zaplatit nedá (false).
        /// </summary>
        public bool CanAfford(IReadOnlyList<ResourceAmount> cost)
        {
            foreach (ResourceAmount item in cost)
            {
                int index = IndexOf(item.ResourceId);
                if (index < 0 || amounts[index] < item.Amount)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Odečte cenu (zahájení stavby, úkol 4.3). Volá jen simulace a jen po
        /// úspěšném <see cref="CanAfford"/> – zásoba nikdy neklesne pod nulu.
        /// </summary>
        /// <exception cref="InvalidOperationException">Když na cenu hráč nemá (chyba v kódu simulace).</exception>
        internal void Spend(IReadOnlyList<ResourceAmount> cost)
        {
            if (!CanAfford(cost))
            {
                throw new InvalidOperationException("Hráč nemá na cenu – Spend se volá jen po CanAfford.");
            }

            foreach (ResourceAmount item in cost)
            {
                amounts[IndexOf(item.ResourceId)] -= item.Amount;
            }
        }

        /// <summary>
        /// Vrátí hráči celou cenu <paramref name="cost"/> (zrušení položky fronty
        /// výroby, zničení budovy s frontou – úkol 4.4: 100 %).
        /// </summary>
        /// <exception cref="ArgumentException">Když surovina ceny není v sadě hráče (zaplatit ji nemohl).</exception>
        internal void Refund(IReadOnlyList<ResourceAmount> cost)
        {
            foreach (ResourceAmount item in cost)
            {
                Add(item.ResourceId, item.Amount);
            }
        }

        /// <summary>Lineární hledání – sada má 6 položek, slovník by byl pomalejší.</summary>
        private int IndexOf(string resourceId)
        {
            for (int i = 0; i < resourceIds.Length; i++)
            {
                if (string.Equals(resourceIds[i], resourceId, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Přidá zásobu do hashe stavu.
        /// DETERMINISMUS: pořadí = pořadí sady rasy, stejné na všech počítačích.
        /// </summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(resourceIds.Length);
            for (int i = 0; i < resourceIds.Length; i++)
            {
                hasher.Add(resourceIds[i]);
                hasher.Add(amounts[i]);
            }
        }

        /// <summary>Zapíše zásobu do snapshotu.</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(resourceIds.Length);
            for (int i = 0; i < resourceIds.Length; i++)
            {
                writer.Write(resourceIds[i]);
                writer.Write(amounts[i]);
            }
        }

        /// <summary>Načte zásobu ze snapshotu – přesný opak <see cref="WriteTo"/>.</summary>
        /// <exception cref="InvalidDataException">Pro neplatná data.</exception>
        internal static PlayerResources ReadFrom(BinaryReader reader)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > MaxSnapshotResources)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný počet surovin hráče.");
            }

            var ids = new string[count];
            var values = new int[count];
            for (int i = 0; i < count; i++)
            {
                ids[i] = reader.ReadString();
                values[i] = reader.ReadInt32();
                if (values[i] < 0 || Array.IndexOf(ids, ids[i]) != i)
                {
                    throw new InvalidDataException("Snapshot obsahuje neplatnou zásobu surovin hráče.");
                }
            }

            return new PlayerResources(ids, values);
        }
    }
}
