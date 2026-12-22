using System;
using System.Collections.Generic;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Nastavení zápasu, jak ho hráči zvolili v menu: hráči (tým a rasa),
    /// bohatost surovin a startovní suroviny (CLAUDE.md, „Nastavení zápasu“).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Replay = seed + mapa + nastavení zápasu + Commandy. Nastavení proto
    /// obsahuje jen VOLBY (id z <c>data/match.json</c>, id ras), ne vypočtená
    /// čísla – čísla z nich při startu odvodí <see cref="World"/> z herních dat.
    /// </para>
    /// <para>
    /// Volby se uplatní jednou při vytvoření světa: bohatost vynásobí zásobu
    /// ložisek, startovní suroviny naplní zásoby hráčů. Výsledek je pak stav
    /// (hash, snapshot); samotné nastavení se do snapshotu nedává.
    /// </para>
    /// </remarks>
    public sealed class MatchSettings
    {
        /// <summary>Vytvoří nastavení zápasu.</summary>
        /// <param name="players">Hráči podle PlayerId (index = číslo hráče).</param>
        /// <param name="resourceRichness">Id volby bohatosti surovin (<c>low</c> / <c>normal</c> / <c>high</c>).</param>
        /// <param name="startingResources">Id volby startovních surovin.</param>
        public MatchSettings(IReadOnlyList<PlayerSetup> players, string resourceRichness, string startingResources)
        {
            Players = players ?? throw new ArgumentNullException(nameof(players));
            ResourceRichness = resourceRichness ?? throw new ArgumentNullException(nameof(resourceRichness));
            StartingResources = startingResources ?? throw new ArgumentNullException(nameof(startingResources));
        }

        /// <summary>Hráči zápasu; index v seznamu = PlayerId.</summary>
        public IReadOnlyList<PlayerSetup> Players { get; }

        /// <summary>Id zvolené bohatosti surovin.</summary>
        public string ResourceRichness { get; }

        /// <summary>Id zvolených startovních surovin.</summary>
        public string StartingResources { get; }

        /// <summary>
        /// Povolit ladicí příkazy (panel F3: suroviny, jednotka…)? Výchozí ne – ve skutečném
        /// zápasu by to bylo podvádění. Zapíná je jen ladicí / ukázkový zápas.
        /// </summary>
        public bool AllowDebugCommands { get; init; }

        /// <summary>
        /// Nastavení s výchozími volbami z dat (<c>default_*</c> v <c>match.json</c>)
        /// a hráči <paramref name="players"/>.
        /// </summary>
        public static MatchSettings WithDefaults(GameData data, IReadOnlyList<PlayerSetup> players)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            return new MatchSettings(players, data.Match.DefaultResourceRichness, data.Match.DefaultStartingResources);
        }
    }
}
