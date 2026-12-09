using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Pomůcky pro „skutečně zaplacenou cenu“ (úkol 4.5): položka fronty výroby
    /// i rozestavěná budova si při zaplacení uloží KOPII ceny a veškeré vracení
    /// surovin se počítá z ní, ne z aktuálních dat.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Proč kopie: cena v datech se může změnit (vylepšení, slevy, nová verze dat
    /// u uložené hry). Hráč má dostat zpět to, co skutečně zaplatil – proto je
    /// zaplacená částka součást STAVU (hash, snapshot), ne odkaz do dat.
    /// </para>
    /// <para>
    /// DETERMINISMUS: pořadí položek je pořadí ceny v datech (seřazené podle id
    /// suroviny, <see cref="ResourceAmount.ReadCost"/>) a kopie ho zachová;
    /// vše celočíselně.
    /// </para>
    /// </remarks>
    internal static class CostRecord
    {
        /// <summary>Nejvíc položek ceny, které snapshot přijme (pojistka proti poškozenému souboru).</summary>
        private const int MaxSnapshotItems = 64;

        /// <summary>Nejdelší id suroviny, které snapshot přijme.</summary>
        private const int MaxSnapshotIdLength = 64;

        /// <summary>Neměnná kopie ceny (seznam se už nedá změnit zvenku).</summary>
        internal static IReadOnlyList<ResourceAmount> Copy(IReadOnlyList<ResourceAmount> cost)
        {
            var copy = new ResourceAmount[cost.Count];
            for (int i = 0; i < copy.Length; i++)
            {
                copy[i] = cost[i];
            }

            return Array.AsReadOnly(copy);
        }

        /// <summary>
        /// <paramref name="percent"/> % z každé položky ceny, zaokrouhleno DOLŮ
        /// (celočíselně, <see cref="MatchOptions.ApplyPercent"/>): 75 × 50 % = 37.
        /// </summary>
        internal static IReadOnlyList<ResourceAmount> Percent(IReadOnlyList<ResourceAmount> cost, int percent)
        {
            var result = new ResourceAmount[cost.Count];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = new ResourceAmount(cost[i].ResourceId, MatchOptions.ApplyPercent(cost[i].Amount, percent));
            }

            return result;
        }

        /// <summary>Přidá cenu do hashe (počet, pak dvojice id – množství).</summary>
        internal static void AddToHash(ref StateHasher hasher, IReadOnlyList<ResourceAmount> cost)
        {
            hasher.Add(cost.Count);
            foreach (ResourceAmount item in cost)
            {
                hasher.Add(item.ResourceId);
                hasher.Add(item.Amount);
            }
        }

        /// <summary>Zapíše cenu do snapshotu.</summary>
        internal static void Write(BinaryWriter writer, IReadOnlyList<ResourceAmount> cost)
        {
            writer.Write(cost.Count);
            foreach (ResourceAmount item in cost)
            {
                writer.Write(item.ResourceId);
                writer.Write(item.Amount);
            }
        }

        /// <summary>Načte cenu ze snapshotu – opak <see cref="Write"/>.</summary>
        /// <exception cref="InvalidDataException">Pro neplatný počet, id nebo zápornou částku.</exception>
        internal static IReadOnlyList<ResourceAmount> Read(BinaryReader reader)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > MaxSnapshotItems)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatnou zaplacenou cenu.");
            }

            var cost = new ResourceAmount[count];
            for (int i = 0; i < count; i++)
            {
                string id = reader.ReadString();
                int amount = reader.ReadInt32();
                if (id.Length == 0 || id.Length > MaxSnapshotIdLength || amount < 0 || amount > DataLimits.MaxResourceAmount)
                {
                    throw new InvalidDataException("Snapshot obsahuje neplatnou položku zaplacené ceny.");
                }

                cost[i] = new ResourceAmount(id, amount);
            }

            return Array.AsReadOnly(cost);
        }
    }
}
