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

        /// <summary>Cache rozložení cílových míst: klíč <see cref="SlotKey"/> → rozložení a parametry, ze kterých vzniklo.</summary>
        private readonly Dictionary<long, CachedLayout> slotLayouts = new Dictionary<long, CachedLayout>();

        /// <summary>Obsazenost míst v tomto kroku (spočítá se líně při prvním dotazu na klíč).</summary>
        private readonly Dictionary<long, SlotOccupancy> occupancy = new Dictionary<long, SlotOccupancy>();

        /// <summary>Pomocný seznam klíčů k smazání z cache (znovu použitý).</summary>
        private readonly List<long> staleKeys = new List<long>();

        /// <summary>Pro každý způsob pohybu: true = vrstva letců (bez hledání cesty, vlastní kolize).</summary>
        private readonly bool[] airLayer;

        /// <summary>Připraví odvozená data pro mapu.</summary>
        public NavigationRuntime(Map map)
        {
            Map = map;
            Pathfinder = new Pathfinder(map);
            Grid = new SpatialGrid(map.Width, map.Height);
            CombatGrid = new SpatialGrid(map.Width, map.Height);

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

        /// <summary>
        /// Prostorová mřížka pro hledání cílů v souboji (úkol 5.1). Zvlášť od
        /// <see cref="Grid"/>: souboj běží PO pohybu a potřebuje nové pozice,
        /// mřížka pohybu je postavená z pozic před ním. Staví ji <see cref="CombatSystem"/>.
        /// </summary>
        public SpatialGrid CombatGrid { get; }

        /// <summary>Pozice jednotek pro <see cref="CombatGrid"/> (podle indexu jednotky, po pohybu).</summary>
        public FixVec2[] CombatPositions { get; private set; } = Array.Empty<FixVec2>();

        /// <summary>Zvětší <see cref="CombatPositions"/> na aspoň <paramref name="count"/> položek.</summary>
        public void EnsureCombatCapacity(int count)
        {
            if (CombatPositions.Length < count)
            {
                CombatPositions = new FixVec2[Math.Max(count, CombatPositions.Length * 2)];
            }
        }

        /// <summary>Pozice jednotek zachycené na začátku fáze kroku (podle indexu jednotky).</summary>
        public FixVec2[] Positions { get; private set; } = Array.Empty<FixVec2>();

        /// <summary>
        /// Pro každou jednotku skupina cílových míst (<see cref="Entity.ArrivalGroupId"/>)
        /// rozkazu, který už SPLNILA (stojí a dorazila), zachycená na začátku
        /// kroku; 0 = žádný nebo se ještě pohybuje.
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

        /// <summary>Pro každou jednotku: v odpuzování uhýbá spojenci, který přichází (pravidlo 4.8).</summary>
        public bool[] PushedByArriving { get; private set; } = Array.Empty<bool>();

        /// <summary>Jednotkový směr, kterým chtěla jednotka v tomto kroku jít (před ořezem); nula = nešla.</summary>
        public FixVec2[] Headings { get; private set; } = Array.Empty<FixVec2>();

        /// <summary>Žádost o uhnutí: index jednotky s předností, která o uhnutí žádá, nebo −1.</summary>
        public int[] YieldRequester { get; private set; } = Array.Empty<int>();

        /// <summary>Stav uhýbání v tomto kroku: 0 = ještě ne, 1 = právě se řeší (ochrana proti cyklu), 2 = hotovo.</summary>
        public byte[] YieldState { get; private set; } = Array.Empty<byte>();

        /// <summary>
        /// Pro každou jednotku: drží přednost dřívějšímu rozkazu (pravidlo B) –
        /// buď ho má poblíž, nebo se dotýká jednotky svého rozkazu, která drží.
        /// Spočítáno na začátku kroku (<see cref="MovePriority.ComputeHolding"/>).
        /// </summary>
        public bool[] Holding { get; private set; } = Array.Empty<bool>();

        /// <summary>Pro každou jednotku: má stanoviště a čeká na procházející jednotky (spočítáno na začátku kroku).</summary>
        public bool[] ReturnWaiting { get; private set; } = Array.Empty<bool>();

        /// <summary>Fronta pro šíření příznaku čekání (znovu použitá).</summary>
        public List<int> WaitingQueue { get; } = new List<int>();

        /// <summary>Dlaždice, na kterých se v posledním sladění změnila znalost týmu (znovu použitý seznam).</summary>
        public List<int> ChangedTiles { get; } = new List<int>();

        /// <summary>
        /// Značky „dlaždice se změnila“ pro rychlý dotaz při přeplánování
        /// (velikost mapy; po použití se vždy vynulují jen nastavené položky).
        /// </summary>
        public bool[] ChangedMarks { get; private set; } = Array.Empty<bool>();

        /// <summary>Pomocný seznam blokujících jednotek (znovu použitý, aby se nealokovalo).</summary>
        public List<int> Blockers { get; } = new List<int>();

        /// <summary>Indexy jednotek, které v tomto kroku dostaly žádost o uhnutí (v pořadí žádostí).</summary>
        public List<int> YieldRequests { get; } = new List<int>();

        /// <summary>
        /// Skupina cílových míst → kolik jejích jednotek už dorazilo (na začátku kroku).
        /// Jen pro vyhledávání, nikdy se přes něj neiteruje.
        /// </summary>
        public Dictionary<int, int> ArrivedCounts { get; } = new Dictionary<int, int>();

        /// <summary>Pomocná množina klíčů cílových míst, které jdoucí jednotky používají (jen pro vyhledávání).</summary>
        public HashSet<long> UsedSlotKeys { get; } = new HashSet<long>();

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
            PushedByArriving = new bool[capacity];
            Headings = new FixVec2[capacity];
            YieldRequester = new int[capacity];
            YieldState = new byte[capacity];
            ReturnWaiting = new bool[capacity];
            Holding = new bool[capacity];
        }

        /// <summary>
        /// Klíč cílových míst: skupina cílových míst (<see cref="Entity.ArrivalGroupId"/>,
        /// u běžného rozkazu = číslo rozkazu) + způsob pohybu (jeden rozkaz má pro
        /// každý způsob pohybu vlastní místa – loď nestojí na souši).
        /// </summary>
        public static long SlotKey(int arrivalGroupId, int movementIndex)
        {
            return ((long)arrivalGroupId << 16) | (uint)movementIndex;
        }

        /// <summary>
        /// Pozice cílových míst rozkazu jdoucí jednotky (seřazené od středu) –
        /// z cache, nebo spočítané z parametrů uložených u jednotky
        /// (<see cref="Entity.ArrivalCenter"/>, <see cref="Entity.SlotCount"/>,
        /// <see cref="Entity.SlotSpacing"/>). Odvozená data: po načtení hry se
        /// spočítají znovu a vyjdou bit po bitu stejně.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: rozložení musí záviset JEN na parametrech jednotky, ne na
        /// tom, co je zrovna v cache (po načtení hry je cache prázdná). U běžného
        /// rozkazu mají všechny jednotky skupiny stejné parametry. U bodu
        /// shromáždění (úkol 4.4) přicházejí jednotky postupně a střed se jim
        /// mohl vyřešit jinak (tým mezitím uviděl novou překážku) – proto se
        /// v cache kontrolují i parametry a při neshodě se rozložení spočítá znovu.
        /// </remarks>
        public FixVec2[] GetSlotLayout(Entity entity)
        {
            long key = SlotKey(entity.ArrivalGroupId, entity.MovementIndex);
            if (!slotLayouts.TryGetValue(key, out CachedLayout? cached) || !cached.Matches(entity))
            {
                FixVec2[] layout = ArrivalSlots.Generate(Map, entity.MovementIndex, airLayer[entity.MovementIndex], entity.ArrivalCenter, entity.SlotCount, entity.SlotSpacing);
                cached = new CachedLayout(entity.ArrivalCenter, entity.SlotCount, entity.SlotSpacing, layout);
                slotLayouts[key] = cached;
            }

            return cached.Layout;
        }

        /// <summary>
        /// Obsazenost míst rozkazu jednotky v tomto kroku. Při prvním dotazu se
        /// odvodí ze stavu všech jednotek (místo je obsazené, když ho má některá
        /// jednotka téhož rozkazu a způsobu pohybu – jdoucí i dorazivší).
        /// </summary>
        /// <remarks>
        /// Obsazenost se schválně NEUKLÁDÁ jako stav: je odvoditelná z jednotek,
        /// takže se nemůže rozejít s jejich skutečnými místy (např. když jednotka
        /// dostane jiný rozkaz, její místo se tím samo uvolní).
        /// VÝKON: jeden průchod jednotkami na klíč a krok – jen pro rozkazy,
        /// jejichž jednotka právě vstoupila do okruhu příchodu.
        /// </remarks>
        public SlotOccupancy GetOccupancy(IReadOnlyList<Entity> entities, Entity entity, FixVec2[] layout)
        {
            long key = SlotKey(entity.ArrivalGroupId, entity.MovementIndex);
            if (occupancy.TryGetValue(key, out SlotOccupancy? result))
            {
                return result;
            }

            result = new SlotOccupancy(layout.Length);
            foreach (Entity other in entities)
            {
                if (other.ArrivalGroupId != entity.ArrivalGroupId || other.MovementIndex != entity.MovementIndex)
                {
                    continue;
                }

                result.MemberCount++;
                if (other.SlotIndex >= 0 && other.SlotIndex < layout.Length)
                {
                    result.Occupy(other.SlotIndex);
                }
            }

            occupancy[key] = result;
            return result;
        }

        /// <summary>Zapomene obsazenost z minulého kroku (volá se na začátku kroku).</summary>
        public void ClearOccupancy()
        {
            occupancy.Clear();
        }

        /// <summary>
        /// Smaže z cache rozložení míst rozkazů, které už žádná jdoucí jednotka
        /// nepoužívá. Pořadí mazání na výsledku nezáleží (jen uvolní paměť).
        /// </summary>
        public void PruneSlotLayouts(IReadOnlyList<Entity> entities)
        {
            if (slotLayouts.Count == 0)
            {
                return;
            }

            HashSet<long> used = UsedSlotKeys;
            used.Clear();
            foreach (Entity entity in entities)
            {
                if (entity.HasMoveTarget)
                {
                    used.Add(SlotKey(entity.ArrivalGroupId, entity.MovementIndex));
                }
            }

            staleKeys.Clear();
            foreach (long key in slotLayouts.Keys)
            {
                if (!used.Contains(key))
                {
                    staleKeys.Add(key);
                }
            }

            foreach (long key in staleKeys)
            {
                slotLayouts.Remove(key);
            }
        }

        /// <summary>Uloží právě spočítaný flow field skupiny do cache.</summary>
        public void StoreFlowField(int groupId, FlowField field)
        {
            flowFields[groupId] = field;
        }

        /// <summary>
        /// Flow field skupiny – z cache, nebo (po načtení hry) znovu spočítaný
        /// podle znalosti týmu skupiny <paramref name="knownObstacles"/>.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: pole v cache je vždy shodné s polem spočítaným znovu
        /// z aktuálního stavu (skupina + znalost týmu) – změna znalosti
        /// v dosahu pole ho hned přepočítá (<see cref="KnowledgeReplanner"/>),
        /// změna mimo dosah výsledek ovlivnit nemůže.
        /// </remarks>
        public FlowField GetFlowField(MoveGroup group, int[] knownObstacles)
        {
            if (!flowFields.TryGetValue(group.Id, out FlowField? field))
            {
                field = Pathfinder.RebuildFlowField(group.MovementIndex, group.RequestedGoal, group.Goal, group.CostLimit, knownObstacles);
                flowFields[group.Id] = field;
            }

            return field;
        }

        /// <summary>
        /// Flow field skupiny, jen pokud už je v cache – nic nepočítá ani neukládá.
        /// Pro ladicí zobrazení (<see cref="GameWorld.NavigationDebugView"/>).
        /// </summary>
        public bool TryGetCachedFlowField(int groupId, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out FlowField field)
            => flowFields.TryGetValue(groupId, out field);

        /// <summary>Je flow field skupiny v cache?</summary>
        public bool HasFlowField(int groupId) => flowFields.ContainsKey(groupId);

        /// <summary>Připraví značky změněných dlaždic pro mapu.</summary>
        public bool[] EnsureChangedMarks()
        {
            int tiles = Map.Width * Map.Height;
            if (ChangedMarks.Length != tiles)
            {
                ChangedMarks = new bool[tiles];
            }

            return ChangedMarks;
        }

        /// <summary>Zapomene flow field zrušené skupiny (uvolní paměť).</summary>
        public void ForgetFlowField(int groupId)
        {
            flowFields.Remove(groupId);
        }
    
        /// <summary>Rozložení cílových míst v cache spolu s parametry, ze kterých vzniklo.</summary>
        private sealed class CachedLayout
        {
            public CachedLayout(FixVec2 center, int count, Fix spacing, FixVec2[] layout)
            {
                Center = center;
                Count = count;
                Spacing = spacing;
                Layout = layout;
            }

            public FixVec2 Center { get; }

            public int Count { get; }

            public Fix Spacing { get; }

            public FixVec2[] Layout { get; }

            /// <summary>Vzniklo rozložení ze stejných parametrů, jaké má jednotka?</summary>
            public bool Matches(Entity entity)
            {
                return Center == entity.ArrivalCenter && Count == entity.SlotCount && Spacing == entity.SlotSpacing;
            }
        }
    }

}
