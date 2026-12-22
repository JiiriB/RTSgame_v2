using System;
using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Ukázkový zápas pro úkol 6.1: každý hráč dostane hlavní budovu na svém startu,
    /// stavitele, kteří hned těží, a malou armádu, která po chvíli vyrazí útokem
    /// za pohybu (5.3) na start soupeře – kromě armády místního hráče, kterou
    /// ovládá hráč (6.2). Je na čem ověřit kreslení, interpolaci,
    /// mlhu i ladicí panel, než přijde ovládání (6.2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// PROVIZORNÍ: skutečný začátek zápasu (co hráč na startu dostane) určí nastavení
    /// zápasu v úkolu 6.6. Tahle třída se pak smaže nebo zůstane jen jako ladicí scéna.
    /// </para>
    /// <para>
    /// Rozehrání (<see cref="Setup"/>) zakládá objekty přímo – jako konstruktor světa
    /// nebo testy, před prvním krokem. Vše další jde přes Commandy
    /// (<see cref="CommandsFor"/>), stejnou cestou jako příkazy hráče a AI.
    /// DETERMINISMUS: rozehrání je čistá funkce dat, mapy a seedu – dvě instance hry
    /// dostanou stejný stav i stejné příkazy (ověřuje test).
    /// </para>
    /// </remarks>
    public sealed class DemoScenario
    {
        /// <summary>Počet stavitelů na hráče.</summary>
        public const int BuilderCount = 5;

        /// <summary>Počet bojovníků a zvlášť střelců na hráče.</summary>
        public const int SoldiersPerRole = 5;

        /// <summary>Krok, ve kterém armády vyrazí (5 s hry – je čas se rozhlédnout).</summary>
        public const int AttackTick = 50;

        /// <summary>Kolik nejbližších velkých ložisek si stavitelé rozdělí.</summary>
        private const int GatherSiteCount = 3;

        /// <summary>Jak daleko od budovy se hledají volné dlaždice pro jednotky.</summary>
        private const int MaxPlacementRadius = 12;

        /// <summary>Volba startovních surovin ukázkového zápasu (id z <c>match.json</c>).</summary>
        public const string DemoStartingResources = "high";

        private readonly List<PlayerForces> forces = new List<PlayerForces>();

        /// <summary>Hráč u počítače (jeho armáda nedostane rozkaz k útoku).</summary>
        private int localPlayerId = -1;

        /// <summary>
        /// Nastavení ukázkového zápasu: hráči střídavě elfové / nemrtví, každý sám za sebe.
        /// </summary>
        /// <param name="data">Herní data.</param>
        /// <param name="playerCount">Počet hráčů (nejvýš počet startů mapy).</param>
        /// <remarks>
        /// Startovní suroviny jsou „vysoké“ (<see cref="DemoStartingResources"/>): s normálními
        /// (dřevo 100) by kasárna (dřevo 150) šla postavit až po těžbě dřeva, a tu ukázkoví
        /// stavitelé nedělají – stavbu z ovládání (6.2) by nešlo hned vyzkoušet.
        /// </remarks>
        public static MatchSettings CreateSettings(GameData data, int playerCount)
        {
            var players = new List<PlayerSetup>();
            for (int player = 0; player < playerCount; player++)
            {
                string race = data.Races[player % data.Races.Count].Id;
                players.Add(new PlayerSetup(player, race));
            }

            // Ukázkový zápas je na zkoušení – ladicí příkazy panelu F3 jsou povolené.
            return new MatchSettings(players, data.Match.DefaultResourceRichness, DemoStartingResources) { AllowDebugCommands = true };
        }

        /// <summary>
        /// Rozehraje zápas: hlavní budova na startu každého hráče, stavitelé a vojáci kolem ní.
        /// Volá se jednou, na kroku 0 před prvním <c>Simulation.Step</c>.
        /// </summary>
        /// <param name="world">Svět na kroku 0.</param>
        /// <param name="data">Herní data.</param>
        /// <param name="playerCount">Počet hráčů.</param>
        /// <param name="localPlayerId">
        /// Hráč u počítače: jeho armáda sama neútočí – ovládá ji hráč (úkol 6.2).
        /// Ostatní hráči útočí jako zástupce AI.
        /// </param>
        public void Setup(World world, GameData data, int playerCount, int localPlayerId)
        {
            if (world.CurrentTick != 0)
            {
                throw new InvalidOperationException("Ukázkový zápas se rozehrává jen na kroku 0.");
            }

            forces.Clear();
            this.localPlayerId = localPlayerId;
            for (int player = 0; player < playerCount; player++)
            {
                RaceDef race = data.GetRace(world.GetRace(player));
                BuildingDef main = data.GetBuilding(race.MainBuilding);
                TileCoord start = world.Map.StartPositions[player];
                var origin = new TileCoord(start.X - (main.Width / 2), start.Y - (main.Height / 2));
                var playerForces = new PlayerForces(player, start);
                if (CanPlace(world, main, origin))
                {
                    world.CreateBuilding(player, main, origin);
                }

                var used = new HashSet<TileCoord>();
                UnitDef builder = data.GetUnit(race.Builder);
                for (int i = 0; i < BuilderCount; i++)
                {
                    TryCreate(world, data, player, builder, start, used, playerForces.Builders);
                }

                foreach (UnitDef unit in data.GetUnitsOfRace(race.Id))
                {
                    if (unit.Role == UnitRole.Builder)
                    {
                        continue;
                    }

                    for (int i = 0; i < SoldiersPerRole; i++)
                    {
                        TryCreate(world, data, player, unit, start, used, playerForces.Soldiers);
                    }
                }

                forces.Add(playerForces);
            }
        }

        /// <summary>
        /// Příkazy ukázkového zápasu pro aktuální krok světa (<see cref="World.CurrentTick"/>).
        /// </summary>
        public List<Command> CommandsFor(World world)
        {
            var commands = new List<Command>();
            int tick = world.CurrentTick;
            if (tick == 0)
            {
                foreach (PlayerForces player in forces)
                {
                    AddGatherCommands(world, player, commands);
                }
            }
            else if (tick == AttackTick && forces.Count > 1)
            {
                for (int i = 0; i < forces.Count; i++)
                {
                    PlayerForces player = forces[i];
                    PlayerForces enemy = forces[(i + 1) % forces.Count];
                    if (player.Soldiers.Count > 0 && player.PlayerId != localPlayerId)
                    {
                        commands.Add(new AttackMoveCommand(player.PlayerId, tick, player.Soldiers, enemy.Start.Center));
                    }
                }
            }

            return commands;
        }

        /// <summary>Stavitelé se rozdělí mezi nejbližší velká ložiska (zlato, kámen, železo…).</summary>
        private static void AddGatherCommands(World world, PlayerForces player, List<Command> commands)
        {
            // DETERMINISMUS: ložiska v pořadí EntityId, řazení stabilní (OrderBy by šlo také);
            // shoda vzdálenosti → dřívější (nižší EntityId) ložisko.
            var large = new List<ResourceDeposit>();
            foreach (ResourceDeposit deposit in world.Deposits)
            {
                if (deposit.Type.MaxWorkers > 1 && !deposit.IsDepleted)
                {
                    large.Add(deposit);
                }
            }

            var sites = new List<ResourceDeposit>();
            for (int n = 0; n < GatherSiteCount && large.Count > 0; n++)
            {
                int best = 0;
                for (int i = 1; i < large.Count; i++)
                {
                    if (DistanceSquared(large[i], player.Start) < DistanceSquared(large[best], player.Start))
                    {
                        best = i;
                    }
                }

                sites.Add(large[best]);
                large.RemoveAt(best);
            }

            for (int i = 0; i < player.Builders.Count && sites.Count > 0; i++)
            {
                commands.Add(new GatherCommand(player.PlayerId, 0, player.Builders[i], sites[i % sites.Count].Id));
            }
        }

        /// <summary>Druhá mocnina vzdálenosti středu ložiska od dlaždice (celočíselně).</summary>
        private static long DistanceSquared(ResourceDeposit deposit, TileCoord tile)
        {
            long dx = (2L * deposit.Origin.X) + deposit.Width - (2L * tile.X);
            long dy = (2L * deposit.Origin.Y) + deposit.Height - (2L * tile.Y);
            return (dx * dx) + (dy * dy);
        }

        /// <summary>Smí budova stát na místě (na mapě, volné, povolený terén)?</summary>
        private static bool CanPlace(World world, BuildingDef building, TileCoord origin)
        {
            if (!world.Map.IsInside(origin) || !world.Map.IsInside(origin.X + building.Width - 1, origin.Y + building.Height - 1)
                || !world.IsAreaFree(origin, building.Width, building.Height))
            {
                return false;
            }

            for (int y = origin.Y; y < origin.Y + building.Height; y++)
            {
                for (int x = origin.X; x < origin.X + building.Width; x++)
                {
                    if (!Contains(building.AllowedTerrain, world.Map.GetTerrainType(x, y).Id))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool Contains(IReadOnlyList<string> list, string value)
        {
            foreach (string item in list)
            {
                if (string.Equals(item, value, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Postaví jednotku na nejbližší volnou průchozí dlaždici kolem startu
        /// (soustředné čtverce, řádky shora a zleva – pevné pořadí).
        /// </summary>
        private static void TryCreate(World world, GameData data, int player, UnitDef unit, TileCoord start, HashSet<TileCoord> used, List<EntityId> created)
        {
            int movement = data.Movement.IndexOfMovement(unit.MovementType);
            for (int radius = 1; radius <= MaxPlacementRadius; radius++)
            {
                for (int y = start.Y - radius; y <= start.Y + radius; y++)
                {
                    for (int x = start.X - radius; x <= start.X + radius; x++)
                    {
                        bool onRing = Math.Abs(x - start.X) == radius || Math.Abs(y - start.Y) == radius;
                        var tile = new TileCoord(x, y);
                        if (!onRing || used.Contains(tile) || !world.Map.IsInside(tile)
                            || !world.Map.IsPassable(movement, x, y) || !world.IsAreaFree(tile, 1, 1))
                        {
                            continue;
                        }

                        used.Add(tile);
                        created.Add(world.CreateUnit(player, unit, tile.Center).Id);
                        return;
                    }
                }
            }
        }

        /// <summary>Jednotky jednoho hráče z rozehrání.</summary>
        private sealed class PlayerForces
        {
            public PlayerForces(int playerId, TileCoord start)
            {
                PlayerId = playerId;
                Start = start;
            }

            public int PlayerId { get; }

            public TileCoord Start { get; }

            public List<EntityId> Builders { get; } = new List<EntityId>();

            public List<EntityId> Soldiers { get; } = new List<EntityId>();
        }
    }
}
