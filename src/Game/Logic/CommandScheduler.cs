using System;
using System.Collections.Generic;
using Rts.Sim.Commands;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Fronta příkazů místního hráče čekajících na svůj krok (zpoždění příkazů, úkol 6.2).
    /// Ovládání příkaz vytvoří s krokem <see cref="NextTick"/>, uloží ho sem a relace
    /// si ho vyzvedne, až krok nastane (<see cref="TakeFor"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Tohle je místo, kde se v multiplayeru napojí síť: příkaz se místo do fronty
    /// pošle ostatním hráčům a fronta se naplní příkazy všech. Proto se příkaz
    /// vytváří s pevným číslem kroku už při zadání – v lockstepu je krok
    /// součástí příkazu (CLAUDE.md, sekce 2).
    /// </para>
    /// <para>
    /// Slovník podle kroku je jen v prezentaci; pořadí příkazů JEDNOHO kroku se
    /// zachová (seznam), mezi hráči je pak seřadí simulace sama (<c>Simulation.Step</c>).
    /// </para>
    /// </remarks>
    public sealed class CommandScheduler
    {
        private readonly Dictionary<int, List<Command>> byTick = new Dictionary<int, List<Command>>();
        private readonly CommandSettings settings;

        /// <summary>Vytvoří frontu s daným zpožděním.</summary>
        public CommandScheduler(CommandSettings settings)
        {
            this.settings = settings;
            if (settings.DelayTicks < 1)
            {
                // Zpoždění 0 by znamenalo „vykonat v kroku, který možná už běží“ – v lockstepu nesmysl.
                throw new ArgumentException("Zpoždění příkazů musí být aspoň 1 krok.", nameof(settings));
            }
        }

        /// <summary>Počet příkazů, které čekají.</summary>
        public int PendingCount
        {
            get
            {
                int count = 0;
                foreach (List<Command> list in byTick.Values)
                {
                    count += list.Count;
                }

                return count;
            }
        }

        /// <summary>
        /// Krok, do kterého se má zapsat právě zadaný příkaz: aktuální krok + zpoždění.
        /// </summary>
        /// <param name="currentTick"><c>World.CurrentTick</c> – krok, který se provede jako příští.</param>
        public int NextTick(int currentTick) => currentTick + settings.DelayTicks;

        /// <summary>Zařadí příkaz (jeho <see cref="Command.Tick"/> už musí být nastavený).</summary>
        public void Schedule(Command command)
        {
            if (!byTick.TryGetValue(command.Tick, out List<Command>? list))
            {
                list = new List<Command>();
                byTick[command.Tick] = list;
            }

            list.Add(command);
        }

        /// <summary>
        /// Vyzvedne příkazy pro krok <paramref name="tick"/> (a zapomene je).
        /// Příkazy pro starší krok by byly chyba – vyhodí výjimku, ať se neztratí potichu.
        /// </summary>
        public List<Command> TakeFor(int tick)
        {
            foreach (int pending in byTick.Keys)
            {
                if (pending < tick)
                {
                    throw new InvalidOperationException("Příkaz pro krok " + pending + " nebyl vykonán (teď je krok " + tick + ").");
                }
            }

            if (byTick.Remove(tick, out List<Command>? commands))
            {
                return commands;
            }

            return new List<Command>();
        }
    }
}
