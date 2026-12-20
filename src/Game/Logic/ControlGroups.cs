using System.Collections.Generic;
using Rts.Sim.Core;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Skupiny jednotek (úkol 6.2): Ctrl + 1–9 uloží výběr, číslo ho vybere,
    /// dvojí stisk čísla přesune kameru na skupinu.
    /// </summary>
    /// <remarks>
    /// Lokální stav hráče – není ve stavu simulace, v hashi ani v uložené hře
    /// (rozhodnuto 12/2026). Mrtvé jednotky se ze skupiny vyřadí, až se skupina použije.
    /// </remarks>
    public sealed class ControlGroups
    {
        /// <summary>Počet skupin (klávesy 1–9).</summary>
        public const int GroupCount = 9;

        /// <summary>Dva stisky čísla do této doby = „dvojí stisk“ (přesun kamery), v sekundách.</summary>
        public const double DoublePressSeconds = 0.4;

        private readonly List<EntityId>[] groups = new List<EntityId>[GroupCount + 1];
        private int lastGroup = -1;
        private double lastPressTime = double.NegativeInfinity;

        /// <summary>Vytvoří prázdné skupiny.</summary>
        public ControlGroups()
        {
            for (int i = 0; i < groups.Length; i++)
            {
                groups[i] = new List<EntityId>();
            }
        }

        /// <summary>Uloží jednotky do skupiny 1–9 (nahradí dosavadní obsah).</summary>
        public void Assign(int group, IReadOnlyList<EntityId> units)
        {
            List<EntityId> target = groups[CheckGroup(group)];
            target.Clear();
            target.AddRange(units);
        }

        /// <summary>
        /// Vyvolá skupinu: vrátí její žijící jednotky (mrtvé vyřadí) a řekne,
        /// jestli šlo o dvojí stisk (pak se má kamera přesunout na skupinu).
        /// </summary>
        /// <param name="group">Číslo skupiny 1–9.</param>
        /// <param name="nowSeconds">Reálný čas stisku v sekundách (stačí monotónní).</param>
        /// <param name="isAlive">Žije jednotka?</param>
        /// <param name="doublePress">True při druhém stisku téhož čísla v krátké době.</param>
        public IReadOnlyList<EntityId> Recall(int group, double nowSeconds, System.Func<EntityId, bool> isAlive, out bool doublePress)
        {
            List<EntityId> units = groups[CheckGroup(group)];
            units.RemoveAll(id => !isAlive(id));
            doublePress = group == lastGroup && nowSeconds - lastPressTime <= DoublePressSeconds;

            // Po dvojím stisku začíná počítání znovu – trojí stisk není „další dvojí“.
            lastGroup = doublePress ? -1 : group;
            lastPressTime = nowSeconds;
            return units;
        }

        private static int CheckGroup(int group)
        {
            if (group < 1 || group > GroupCount)
            {
                throw new System.ArgumentOutOfRangeException(nameof(group), "Skupiny jsou 1–" + GroupCount + ".");
            }

            return group;
        }
    }
}
