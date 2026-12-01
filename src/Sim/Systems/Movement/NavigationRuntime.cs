using System;
using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Odvozená (neukládaná) data pohybu jednoho světa: hledání cesty,
    /// cache flow fieldů skupin, prostorová mřížka a pomocná pole kroku.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Nic z toho není stav hry – vše jde kdykoli spočítat znovu ze stavu
    /// a mapy. Proto to není v hashi ani ve snapshotu a po načtení hry
    /// se to vytvoří prázdné (CLAUDE.md, sekce 2: „Odvozená data… po načtení
    /// se přepočítají“). Flow field skupiny se pak dopočítá při prvním použití
    /// a je bit po bitu stejný jako před uložením, protože vychází jen
    /// z neměnné mapy a z cíle a limitu ceny uložených ve <see cref="MoveGroup"/>.
    /// </para>
    /// <para>
    /// Patří vždy jednomu světu: A* má sdílená pomocná pole, takže dvě
    /// simulace nesmí sdílet jeden <see cref="Pathfinding.Pathfinder"/>.
    /// </para>
    /// </remarks>
    internal sealed class NavigationRuntime
    {
        private readonly Dictionary<int, FlowField> flowFields = new Dictionary<int, FlowField>();

        /// <summary>Pro každý způsob pohybu: true = vrstva letců (bez hledání cesty, vlastní kolize).</summary>
        private readonly bool[] airLayer;

        /// <summary>Připraví odvozená data pro mapu.</summary>
        public NavigationRuntime(Map map)
        {
            Map = map;
            Pathfinder = new Pathfinder(map);
            Grid = new SpatialGrid(map.Width, map.Height);

            airLayer = new bool[map.Movement.MovementTypes.Count];
            for (int i = 0; i < airLayer.Length; i++)
            {
                airLayer[i] = !map.Movement.MovementTypes[i].UsesPathfinding;
            }
        }

        /// <summary>Mapa světa.</summary>
        public Map Map { get; }

        /// <summary>Hledání cesty (A*, flow field) pro tuto mapu.</summary>
        public Pathfinder Pathfinder { get; }

        /// <summary>Prostorová mřížka jednotek (staví ji <see cref="MovementSystem"/>).</summary>
        public SpatialGrid Grid { get; }

        /// <summary>Pozice jednotek zachycené na začátku fáze kroku (podle indexu jednotky).</summary>
        public FixVec2[] Positions { get; private set; } = Array.Empty<FixVec2>();

        /// <summary>
        /// Pro každou jednotku číslo rozkazu, který už SPLNILA (stojí a dorazila),
        /// zachycené na začátku kroku; 0 = žádný nebo se ještě pohybuje.
        /// </summary>
        public int[] ArrivedOrders { get; private set; } = Array.Empty<int>();

        /// <summary>Spočítaná odstrčení jednotek (podle indexu jednotky).</summary>
        public FixVec2[] Pushes { get; private set; } = Array.Empty<FixVec2>();

        /// <summary>Pozice jednotek na úplném začátku kroku – z nich a z pozic po řízení vychází směr chůze.</summary>
        public FixVec2[] StepStartPositions { get; private set; } = Array.Empty<FixVec2>();

        /// <summary>Pro každou jednotku: má rozkaz k pohybu (zachyceno na začátku odpuzování).</summary>
        public bool[] Moving { get; private set; } = Array.Empty<bool>();

        /// <summary>Pro každou jednotku: v tomto kroku uhýbá spojenci (má si zapamatovat stanoviště).</summary>
        public bool[] Yielding { get; private set; } = Array.Empty<bool>();

        /// <summary>
        /// Číslo rozkazu → kolik jeho jednotek už dorazilo (na začátku kroku).
        /// Jen pro vyhledávání, nikdy se přes něj neiteruje.
        /// </summary>
        public Dictionary<int, int> ArrivedCounts { get; } = new Dictionary<int, int>();

        /// <summary>Pomocná množina čísel skupin, které jednotky ještě používají (jen pro vyhledávání).</summary>
        public HashSet<int> UsedGroups { get; } = new HashSet<int>();

        /// <summary>True, pokud způsob pohybu patří do vrstvy letců.</summary>
        public bool IsAirLayer(int movementIndex) => airLayer[movementIndex];

        /// <summary>Zvětší pomocná pole na aspoň <paramref name="count"/> jednotek.</summary>
        public void EnsureCapacity(int count)
        {
            if (Positions.Length >= count)
            {
                return;
            }

            // Rezerva, aby se pole při přibývání jednotek nealokovala každý krok.
            int capacity = Math.Max(count, Positions.Length * 2);
            Positions = new FixVec2[capacity];
            ArrivedOrders = new int[capacity];
            Pushes = new FixVec2[capacity];
            StepStartPositions = new FixVec2[capacity];
            Moving = new bool[capacity];
            Yielding = new bool[capacity];
        }

        /// <summary>Uloží právě spočítaný flow field skupiny do cache.</summary>
        public void StoreFlowField(int groupId, FlowField field)
        {
            flowFields[groupId] = field;
        }

        /// <summary>
        /// Flow field skupiny – z cache, nebo (po načtení hry) znovu spočítaný.
        /// </summary>
        public FlowField GetFlowField(MoveGroup group)
        {
            if (!flowFields.TryGetValue(group.Id, out FlowField? field))
            {
                field = Pathfinder.RebuildFlowField(group.MovementIndex, group.RequestedGoal, group.Goal, group.CostLimit);
                flowFields[group.Id] = field;
            }

            return field;
        }

        /// <summary>Zapomene flow field zrušené skupiny (uvolní paměť).</summary>
        public void ForgetFlowField(int groupId)
        {
            flowFields.Remove(groupId);
        }
    }
}
