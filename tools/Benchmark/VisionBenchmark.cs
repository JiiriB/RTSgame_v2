using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Rts.Sim;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;

namespace Rts.Tools.Benchmark
{
    /// <summary>
    /// Měření viditelnosti (úkol 3.6): 8 hráčů × 200 jednotek na mapě 512 × 512.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Metoda A/B:</b> stejná scéna se spustí dvakrát – jednou s dohledem
    /// <see cref="SightTiles"/> dlaždic, jednou s dohledem 0. Pohyb je v obou
    /// bězích totožný (ložiska mapy znají všechny týmy od začátku a nic nového
    /// nevzniká, takže se znalost nemění a nic se nepřeplánuje). Rozdíl
    /// mediánů času kroku je tedy cena viditelnosti. Měřit systém zvlášť nejde
    /// – běží uvnitř <see cref="Simulation.Step"/> a pozice jednotek mění jen pohyb.
    /// </para>
    /// <para>
    /// Scény: <b>letci rychlostí 1 dlaždice/krok</b> – každý krok přejdou VŠICHNI
    /// na novou dlaždici a přerazítkují kruh (nejhorší případ inkrementálního
    /// přepočtu); <b>pěchota rychlostí 3/10</b> – typický pochod, novou dlaždici
    /// má za krok jen asi třetina jednotek.
    /// Navíc „studené“ razítkování: po načtení uložené hry se kruhy všech
    /// jednotek razítkují znovu (počty pohledů jsou odvozená data).
    /// </para>
    /// </remarks>
    internal static class VisionBenchmark
    {
        /// <summary>Jednotek na hráče (limit populace 200 při populaci 1).</summary>
        private const int UnitsPerPlayer = 200;

        /// <summary>Dohled v dlaždicích (jako bojovníci v datech).</summary>
        private const int SightTiles = 9;

        /// <summary>Počet měřených kroků (medián).</summary>
        private const int Repetitions = 101;

        /// <summary>
        /// Zahřívací kroky před měřením (JIT, viz <see cref="BenchTimer"/>). Pevný
        /// počet, ne čas: obě simulace musí udělat stejně kroků, aby byl pohyb
        /// shodný a rozdíl časů dával smysl.
        /// </summary>
        private const int WarmUpTicks = 40;

        /// <summary>Počet opakování studeného razítkování.</summary>
        private const int ColdRepetitions = 11;

        /// <summary>Počet zahřívacích načtení před měřením studeného razítkování.</summary>
        private const int MinWarmUpLoads = 3;

        /// <summary>Počet milisekund v sekundě (převod tiků Stopwatch na ms).</summary>
        private const double MillisecondsPerSecond = 1000.0;

        /// <summary>Spustí měření a vypíše tabulku.</summary>
        public static void Run(Map map)
        {
            int players = map.PlayerCount;
            Console.WriteLine("## Viditelnost – " + players + " hráčů × " + UnitsPerPlayer + " jednotek, dohled " + SightTiles + " (medián z " + Repetitions + " kroků)");
            Console.WriteLine();
            Console.WriteLine("| Scéna | ms za krok s dohledem | ms za krok bez dohledu | viditelnost ms za krok |");
            Console.WriteLine("|---|---:|---:|---:|");

            int air = map.Movement.IndexOfMovement("air");
            int ground = map.Movement.IndexOfMovement("ground");
            Measure(map, "letci, rychlost 1 (všichni mění dlaždici)", air, Fix.One);
            Measure(map, "pěchota, rychlost 3/10", ground, Fix.FromFraction(3, 10));
            Console.WriteLine();

            double cold = MeasureColdStamp(map, ground);
            Console.WriteLine("Studené razítkování všech " + (players * UnitsPerPlayer) + " kruhů (po načtení hry): " + cold.ToString("0.000") + " ms");
            Console.WriteLine();
        }

        /// <summary>Změří jednu scénu s dohledem a bez něj a vypíše řádek tabulky.</summary>
        private static void Measure(Map map, string name, int movementIndex, Fix speed)
        {
            Simulation withSight = CreateArmies(map, movementIndex, speed, Fix.FromInt(SightTiles));
            Simulation withoutSight = CreateArmies(map, movementIndex, speed, Fix.Zero);
            for (int i = 0; i < WarmUpTicks; i++)
            {
                withSight.Step(Array.Empty<Command>());
                withoutSight.Step(Array.Empty<Command>());
            }

            // Kroky se střídají, aby obě simulace měřil stejný „stav“ počítače.
            var onSamples = new double[Repetitions];
            var offSamples = new double[Repetitions];
            for (int i = 0; i < Repetitions; i++)
            {
                onSamples[i] = TimeStep(withSight);
                offSamples[i] = TimeStep(withoutSight);
            }

            Array.Sort(onSamples);
            Array.Sort(offSamples);
            double on = onSamples[Repetitions / 2];
            double off = offSamples[Repetitions / 2];
            if (!SamePositions(withSight.World, withoutSight.World))
            {
                Console.WriteLine("| " + name + " | POZOR: pohyb se v bězích liší, rozdíl neplatí | | |");
                return;
            }

            Console.WriteLine("| " + name + " | " + on.ToString("0.000") + " | " + off.ToString("0.000") + " | " + (on - off).ToString("0.000") + " |");
        }

        /// <summary>Změří jeden krok simulace v ms.</summary>
        private static double TimeStep(Simulation simulation)
        {
            long start = Stopwatch.GetTimestamp();
            simulation.Step(Array.Empty<Command>());
            return (Stopwatch.GetTimestamp() - start) * MillisecondsPerSecond / Stopwatch.Frequency;
        }

        /// <summary>Mají všechny jednotky v obou světech stejnou pozici? (Kontrola metody A/B.)</summary>
        private static bool SamePositions(World a, World b)
        {
            if (a.Entities.Count != b.Entities.Count)
            {
                return false;
            }

            for (int i = 0; i < a.Entities.Count; i++)
            {
                if (a.Entities[i].Position != b.Entities[i].Position)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Uloží a načte svět s armádami a změří první krok viditelnosti
        /// (razítkování všech kruhů od nuly). Medián z <see cref="ColdRepetitions"/>.
        /// </summary>
        private static double MeasureColdStamp(Map map, int movementIndex)
        {
            // Bez rozkazů: jinak by první krok po načtení spočítal i flow fieldy
            // skupin (cache je odvozená a po načtení prázdná) a měřilo by se hlavně to.
            Simulation simulation = CreateArmies(map, movementIndex, Fix.FromFraction(3, 10), Fix.FromInt(SightTiles), giveOrders: false);
            byte[] snapshot;
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream))
                {
                    simulation.World.WriteSnapshot(writer);
                }

                snapshot = stream.ToArray();
            }

            var samples = new double[ColdRepetitions];
            for (int i = -MinWarmUpLoads; i < ColdRepetitions; i++)
            {
                World loaded;
                using (var reader = new BinaryReader(new MemoryStream(snapshot)))
                {
                    loaded = World.ReadSnapshot(reader, map);
                }

                long start = Stopwatch.GetTimestamp();
                VisionSystem.Step(loaded);
                double ms = (Stopwatch.GetTimestamp() - start) * MillisecondsPerSecond / Stopwatch.Frequency;
                if (i >= 0)
                {
                    samples[i] = ms;
                }
            }

            Array.Sort(samples);
            return samples[ColdRepetitions / 2];
        }

        /// <summary>
        /// Každý hráč má <see cref="UnitsPerPlayer"/> jednotek kolem svého startu
        /// a (když <paramref name="giveOrders"/>) všechny dostanou rozkaz na protější start. Jednotky stojí na
        /// soustředných čtvercích kolem startu, v oblasti dosažitelnosti startu.
        /// </summary>
        private static Simulation CreateArmies(Map map, int movementIndex, Fix speed, Fix sight, bool giveOrders = true)
        {
            int ground = map.Movement.IndexOfMovement("ground");
            int players = map.PlayerCount;
            var simulation = new Simulation(1, map);
            World world = simulation.World;
            var commands = new List<Command>();
            for (int p = 0; p < players; p++)
            {
                TileCoord start = map.StartPositions[p];
                TileCoord target = map.StartPositions[(p + (players / 2)) % players];
                int region = map.Regions.GetRegion(ground, start);
                var ids = new List<EntityId>();
                for (int ring = 0; ids.Count < UnitsPerPlayer; ring++)
                {
                    for (int y = start.Y - ring; y <= start.Y + ring && ids.Count < UnitsPerPlayer; y++)
                    {
                        for (int x = start.X - ring; x <= start.X + ring && ids.Count < UnitsPerPlayer; x++)
                        {
                            bool onRing = Math.Abs(x - start.X) == ring || Math.Abs(y - start.Y) == ring;
                            if (!onRing || !map.IsInside(x, y) || map.Regions.GetRegion(ground, x, y) != region || world.Obstacles.IsBlocked(x, y))
                            {
                                continue;
                            }

                            ids.Add(world.CreateEntity(p, new TileCoord(x, y).Center, speed, movementIndex, Fix.FromFraction(2, 5), sight).Id);
                        }
                    }
                }

                if (giveOrders)
                {
                    commands.Add(new MoveCommand(p, 0, ids, target.Center));
                }
            }

            simulation.Step(commands);
            return simulation;
        }
    }
}
