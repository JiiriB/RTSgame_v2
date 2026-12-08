namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Obsazenost cílových míst jednoho rozkazu v jednom kroku (odvozená data,
    /// viz <see cref="NavigationRuntime.GetOccupancy"/>).
    /// </summary>
    internal sealed class SlotOccupancy
    {
        /// <summary>Vytvoří obsazenost pro <paramref name="count"/> míst (všechna volná).</summary>
        public SlotOccupancy(int count)
        {
            Occupied = new bool[count];
        }

        /// <summary>Pro každé místo: true = obsazené.</summary>
        public bool[] Occupied { get; }

        /// <summary>Počet obsazených míst – určuje poloměr shluku pro okruh příchodu (3.7).</summary>
        public int OccupiedCount { get; private set; }

        /// <summary>
        /// Kolik jednotek do skupiny cílových míst patří (jdoucí i dorazivší, se
        /// stejným způsobem pohybu). Omezuje výběr míst u sdílené skupiny bodu
        /// shromáždění (úkol 4.4, viz <see cref="NavigationRuntime.GetOccupancy"/>).
        /// </summary>
        public int MemberCount { get; set; }

        /// <summary>Označí místo jako obsazené (opakované označení nic nezmění).</summary>
        public void Occupy(int index)
        {
            if (!Occupied[index])
            {
                Occupied[index] = true;
                OccupiedCount++;
            }
        }
    }
}
