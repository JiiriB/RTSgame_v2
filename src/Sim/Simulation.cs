using System;
using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;

namespace Rts.Sim
{
    /// <summary>
    /// Řídí běh simulace po krocích: přijme Commandy pro aktuální krok,
    /// provede je a spustí systémy. Je to jediný „motor“ změn stavu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Herní takt: <see cref="TicksPerSecond"/> kroků za sekundu bez ohledu
    /// na FPS. Godot volá <see cref="Step"/> podle reálného času a mezi kroky
    /// jen vizuálně interpoluje pozice.
    /// </para>
    /// <para>
    /// Pořadí uvnitř kroku je pevné:
    /// 1) Commandy (seřazené podle hráče), 2) systémy v pevném pořadí,
    /// 3) zvýšení <see cref="World.CurrentTick"/>.
    /// Prohození pořadí systémů změní výsledek hry – proto je pořadí
    /// zapsané na jednom místě, tady.
    /// </para>
    /// </remarks>
    public sealed class Simulation
    {
        /// <summary>Počet kroků simulace za sekundu (CLAUDE.md, sekce 1).</summary>
        public const int TicksPerSecond = 10;

        /// <summary>
        /// Jak často (po kolika krocích) si klienti v multiplayeru porovnají
        /// hash stavu kvůli odhalení desyncu. 10 kroků = 1 s hry.
        /// </summary>
        /// <remarks>
        /// Hash prochází celý stav (1 600 jednotek i s cestami), takže počítat
        /// ho každý krok je zbytečně drahé. Desync se neztratí – rozdíl ve stavu
        /// v hashi zůstane i v dalších krocích, jen se odhalí nejvýš o 9 kroků
        /// později. Kratší interval = rychlejší odhalení, delší = méně práce.
        /// </remarks>
        public const int DesyncCheckInterval = 10;

        /// <summary>
        /// True, když se ve stavu s číslem kroku <paramref name="tick"/>
        /// (<see cref="World.CurrentTick"/> po provedení kroku) má porovnat
        /// hash mezi klienty – každý <see cref="DesyncCheckInterval"/>-tý krok.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: rozhoduje jen číslo kroku, takže všichni klienti
        /// počítají hash ve stejných krocích a porovnávají srovnatelné hodnoty.
        /// </remarks>
        public static bool IsDesyncCheckTick(int tick) => tick % DesyncCheckInterval == 0;

        /// <summary>
        /// Hash stavu pro kontrolu desyncu: spočítá ho jen v krocích, kdy se
        /// kontroluje (<see cref="IsDesyncCheckTick"/>), jinak nic nepočítá.
        /// Volá se po <see cref="Step"/>.
        /// </summary>
        /// <param name="hash">Hash stavu, nebo 0 mimo kontrolní krok.</param>
        /// <returns>True, pokud se v tomto kroku kontroluje a <paramref name="hash"/> platí.</returns>
        public bool TryGetDesyncCheckHash(out ulong hash)
        {
            if (!IsDesyncCheckTick(World.CurrentTick))
            {
                hash = 0;
                return false;
            }

            hash = World.ComputeHash();
            return true;
        }

        /// <summary>Vytvoří simulaci s novým světem na mapě <paramref name="map"/> a seedem zápasu.</summary>
        public Simulation(ulong seed, Map map)
            : this(new World(seed, map))
        {
        }

        /// <summary>
        /// Vytvoří simulaci s novým světem a rozdělením hráčů do týmů
        /// (viz <see cref="GameWorld.World(ulong, Map, IReadOnlyList{int})"/>).
        /// </summary>
        public Simulation(ulong seed, Map map, IReadOnlyList<int> playerTeams)
            : this(new World(seed, map, playerTeams))
        {
        }

        /// <summary>
        /// Vytvoří simulaci s novým světem podle nastavení zápasu: týmy, rasy,
        /// bohatost surovin a startovní suroviny
        /// (viz <see cref="GameWorld.World(ulong, Map, Data.GameData, MatchSettings)"/>).
        /// </summary>
        public Simulation(ulong seed, Map map, Data.GameData data, MatchSettings settings)
            : this(new World(seed, map, data, settings))
        {
        }

        /// <summary>
        /// Vytvoří simulaci nad existujícím světem (např. načteným ze snapshotu).
        /// </summary>
        public Simulation(World world)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
        }

        /// <summary>Stav hry. Prezentace ho jen čte.</summary>
        public World World { get; }

        /// <summary>
        /// Počet Commandů, které v posledním kroku neprošly validací a byly
        /// zahozeny. Pro ladění a testy – stav hry to neovlivňuje.
        /// </summary>
        public int LastRejectedCommandCount { get; private set; }

        /// <summary>
        /// Provede jeden krok simulace s Commandy naplánovanými na tento krok.
        /// </summary>
        /// <param name="commands">
        /// Všechny Commandy všech hráčů pro krok <see cref="World.CurrentTick"/>.
        /// Pořadí mezi hráči nehraje roli (seřadí se); pořadí příkazů
        /// jednoho hráče se zachová.
        /// </param>
        /// <exception cref="ArgumentException">
        /// Když některý Command patří k jinému kroku – to je chyba v síťové
        /// vrstvě nebo v přehrávání replaye, ne neplatný příkaz hráče.
        /// </exception>
        public void Step(IReadOnlyList<Command> commands)
        {
            if (commands == null)
            {
                throw new ArgumentNullException(nameof(commands));
            }

            int tick = World.CurrentTick;
            foreach (Command command in commands)
            {
                if (command.Tick != tick)
                {
                    // Command z jiného kroku by na různých klientech mohl skončit
                    // v různých krocích = desync. Raději spadnout hned a nahlas.
                    throw new ArgumentException(
                        "Command pro krok " + command.Tick + " předán do kroku " + tick + ".",
                        nameof(commands));
                }
            }

            // Hlášky pro hráče jsou výstup jednoho kroku (ne stav) – každý krok začíná s prázdnými.
            World.ClearNotifications();

            // Sladění viditelnosti PŘED příkazy a systémy (úkol 5.1). Příkaz k útoku
            // i souboj se ptají „vidí tým cíl?“ – a razítka dohledu jsou odvozená
            // data, která mohou být zastaralá: po načtení hry (neukládají se), po
            // přípravě zápasu nebo po změně mimo krok (testy). V běžném kroku je to
            // levné „nic se nezměnilo“ (viditelnost se naposledy počítala na konci
            // minulého kroku). DETERMINISMUS: původní i načtená hra se tu sladí
            // stejně, takže načtená hra nikdy neuvidí méně než původní.
            VisionSystem.Step(World);
            ExecuteCommands(SortByPlayer(commands));

            // DETERMINISMUS: systémy běží vždy ve stejném pořadí. Souboj, těžba
            // a stavba po pohybu: jednotka, která právě došla na dostřel nebo
            // k práci, udeří / začne pracovat v tomtéž kroku. Souboj před těžbou
            // a stavbou: zabitý stavitel už nepracuje, zničená stavba se nestaví.
            // Viditelnost nakonec: tým vidí z nových pozic a přeplánuje v tomtéž kroku.
            // Následování (úkol 5.5) mezi pohybem a soubojem: zapamatuje si pozici cíle
            // PO pohybu – souboj jednotkami nehýbe, takže zabitý cíl zemře přesně tam,
            // kde si ho následovníci (a bod shromáždění) naposledy zapamatovali.
            MovementSystem.Step(World);
            FollowSystem.Step(World);
            CombatSystem.Step(World);
            GatheringSystem.Step(World);
            ConstructionSystem.Step(World);

            // Výroba po stavbě (budova dokončená v tomto kroku může začít vyrábět
            // až příště – fronta se do ní zadává až po dokončení) a před viditelností,
            // aby nová jednotka viděla hned ve svém prvním kroku.
            ProductionSystem.Step(World);

            // Prohra hráčů a konec zápasu (úkol 5.1) před viditelností: jednotky
            // poraženého hráče zmizí i z dohledu ještě v tomtéž kroku.
            MatchRules.Step(World);
            VisionSystem.Step(World);

            World.CurrentTick = checked(tick + 1);
        }

        /// <summary>Validuje a provede Commandy v daném pořadí.</summary>
        private void ExecuteCommands(List<Command> ordered)
        {
            int rejected = 0;
            foreach (Command command in ordered)
            {
                // Validace až těsně před provedením: dřívější příkaz ve stejném
                // kroku mohl stav změnit (např. budoucí převod jednotek).
                if (command.IsValid(World))
                {
                    command.Execute(World);
                }
                else
                {
                    rejected++;
                    command.OnRejected(World);
                }
            }

            LastRejectedCommandCount = rejected;
        }

        /// <summary>
        /// Seřadí Commandy podle <see cref="Command.PlayerId"/> STABILNĚ –
        /// příkazy jednoho hráče si zachovají vzájemné pořadí.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: po síti přicházejí příkazy hráčů v různém pořadí
        /// (podle rychlosti spojení), na každém počítači jinak. Kdybychom je
        /// prováděli v pořadí příchodu, dva hráči, kteří ve stejném kroku
        /// sáhnou na tutéž věc, by na různých počítačích dopadli různě.
        /// Řazení podle hráče dává všem stejné pořadí.
        ///
        /// Proč vlastní řazení vkládáním (insertion sort) místo
        /// <c>List.Sort</c>: <c>List.Sort</c> NENÍ stabilní, prohodil by
        /// příkazy téhož hráče. (LINQ <c>OrderBy</c> stabilní je, ale alokuje;
        /// příkazů za krok je málo, takže insertion sort je ideální.)
        /// </remarks>
        private static List<Command> SortByPlayer(IReadOnlyList<Command> commands)
        {
            var sorted = new List<Command>(commands.Count);
            foreach (Command command in commands)
            {
                // Najdi místo ZA všemi příkazy se stejným nebo menším PlayerId.
                int index = sorted.Count;
                while (index > 0 && sorted[index - 1].PlayerId > command.PlayerId)
                {
                    index--;
                }

                sorted.Insert(index, command);
            }

            return sorted;
        }
    }
}
