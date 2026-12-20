using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Rts.Sim;
using Rts.Sim.Commands;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Běžící zápas na straně prezentace: načte data a mapu, vytvoří simulaci,
    /// podle reálného času provádí kroky (<see cref="TickClock"/>) a po každém kroku
    /// zachytí pozice pro interpolaci. Uzly Godotu z ní jen čtou.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Hranice „simulace ↔ prezentace“ (CLAUDE.md, sekce 2) je tady: jediné, co
    /// relace do simulace posílá, jsou Commandy v <see cref="Simulation.Step"/>.
    /// Vše ostatní (hodiny, interpolace, měření času, hash pro ladicí panel) jen čte.
    /// </para>
    /// <para>
    /// Třída nezávisí na Godotu, takže ji testy spustí bez okna (src/Game.Tests).
    /// </para>
    /// </remarks>
    public sealed class GameSession
    {
        /// <summary>Převod tiků <see cref="Stopwatch"/> na milisekundy.</summary>
        private static readonly double MillisecondsPerTick = 1000.0 / Stopwatch.Frequency;

        private readonly DemoScenario scenario = new DemoScenario();

        /// <summary>
        /// Načte data, mapu a její grafickou vrstvu a rozehraje ukázkový zápas.
        /// </summary>
        /// <param name="dataDirectory">Složka <c>data/</c> (absolutní cesta).</param>
        /// <param name="mapFile">Soubor mapy relativně ke složce <c>data/maps</c>.</param>
        /// <param name="seed">Seed zápasu.</param>
        /// <param name="localPlayerId">Hráč u tohoto počítače.</param>
        /// <exception cref="GameDataException">Chyba v datech nebo mapě (zastaví start hry).</exception>
        public GameSession(string dataDirectory, string mapFile, ulong seed, int localPlayerId)
            : this(dataDirectory, mapFile, seed, localPlayerId, new CommandSettings())
        {
        }

        /// <summary>
        /// Načte zápas s daným nastavením příkazů (zpoždění – singleplayer / multiplayer).
        /// </summary>
        public GameSession(string dataDirectory, string mapFile, ulong seed, int localPlayerId, CommandSettings commandSettings)
        {
            Scheduler = new CommandScheduler(commandSettings);
            Data = GameDataLoader.Load(dataDirectory);
            string mapPath = Path.Combine(dataDirectory, "maps", mapFile);
            Map = MapLoader.Load(mapPath, Data);
            Surfaces = SurfaceLayer(dataDirectory, mapPath);

            int players = Map.PlayerCount;
            Simulation = new Simulation(seed, Map, Data, DemoScenario.CreateSettings(Data, players));
            scenario.Setup(World, Data, players, localPlayerId);
            Viewer = new ViewerPerspective(localPlayerId, World.TeamOf(localPlayerId));

            // Pozice „před prvním krokem“, aby šlo jednotky kreslit hned.
            Interpolator.Capture(World.Entities);
        }

        /// <summary>Herní data (stejná pro všechny hráče).</summary>
        public GameData Data { get; }

        /// <summary>Herní vrstva mapy.</summary>
        public Map Map { get; }

        /// <summary>Grafická vrstva mapy (povrchy) – jen pro prezentaci.</summary>
        public MapSurfaceLayer Surfaces { get; }

        /// <summary>Simulace zápasu.</summary>
        public Simulation Simulation { get; }

        /// <summary>Stav hry (jen ke čtení).</summary>
        public World World => Simulation.World;

        /// <summary>Příkazy místního hráče čekající na svůj krok (zpoždění příkazů, úkol 6.2).</summary>
        public CommandScheduler Scheduler { get; }

        /// <summary>Hodiny herního taktu.</summary>
        public TickClock Clock { get; } = new TickClock();

        /// <summary>Pozice pro plynulé kreslení mezi kroky.</summary>
        public PositionInterpolator Interpolator { get; } = new PositionInterpolator();

        /// <summary>Délky kroků simulace (ladicí panel).</summary>
        public StepStats Stats { get; } = new StepStats();

        /// <summary>Z čího pohledu se kreslí (mlha války).</summary>
        public ViewerPerspective Viewer { get; }

        /// <summary>Poslední hash stavu z kontroly desyncu (každý 10. krok), jinak 0.</summary>
        public ulong LastHash { get; private set; }

        /// <summary>Krok, ke kterému patří <see cref="LastHash"/>.</summary>
        public int LastHashTick { get; private set; } = -1;

        /// <summary>Kolikrát se od začátku provedl krok (pro prezentaci: „změnil se stav?“).</summary>
        public int StepCount { get; private set; }

        /// <summary>
        /// Posune hodiny o čas snímku a provede kroky, které na něj připadají.
        /// </summary>
        /// <param name="deltaSeconds">Čas od minulého snímku.</param>
        /// <returns>Počet provedených kroků (0 = stav se nezměnil).</returns>
        public int Update(double deltaSeconds)
        {
            int ticks = Clock.Advance(deltaSeconds);
            for (int i = 0; i < ticks; i++)
            {
                RunTick();
            }

            return ticks;
        }

        /// <summary>
        /// Zařadí rozkaz z ovládání (jeho Commandy už mají krok <see cref="CommandTick"/>).
        /// </summary>
        public void Issue(IssuedOrder order)
        {
            foreach (Command command in order.Commands)
            {
                Scheduler.Schedule(command);
            }
        }

        /// <summary>Krok, ve kterém se vykoná právě zadaný příkaz (aktuální + zpoždění).</summary>
        public int CommandTick => Scheduler.NextTick(World.CurrentTick);

        /// <summary>
        /// Provede jeden krok simulace (příkazy ukázkového zápasu a hráče pro tento krok)
        /// a zachytí výsledek.
        /// </summary>
        public void RunTick()
        {
            List<Command> commands = scenario.CommandsFor(World);
            commands.AddRange(Scheduler.TakeFor(World.CurrentTick));

            long started = Stopwatch.GetTimestamp();
            Simulation.Step(commands);
            Stats.Add((Stopwatch.GetTimestamp() - started) * MillisecondsPerTick);

            // Hash se počítá jen v krocích kontroly desyncu (stejně jako v multiplayeru),
            // a mimo měřený čas kroku – je to práce sítě, ne simulace.
            if (Simulation.TryGetDesyncCheckHash(out ulong hash))
            {
                LastHash = hash;
                LastHashTick = World.CurrentTick;
            }

            Interpolator.Capture(World.Entities);
            StepCount++;
        }

        /// <summary>Načte grafickou vrstvu mapy se seznamem povrchů z dat.</summary>
        private static MapSurfaceLayer SurfaceLayer(string dataDirectory, string mapPath)
        {
            SurfaceCatalog catalog = SurfaceCatalog.Load(dataDirectory);
            return MapSurfaceLoader.Load(mapPath, catalog);
        }
    }
}
