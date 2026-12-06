using System;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Nastavení jednoho hráče v zápase: tým a rasa. Součást
    /// <see cref="MatchSettings"/> (a tím i replaye a uložené hry).
    /// </summary>
    public sealed class PlayerSetup
    {
        /// <summary>Vytvoří nastavení hráče.</summary>
        /// <param name="team">Tým (0 až <see cref="Map.MaxPlayers"/> − 1); spoluhráči mají stejné číslo.</param>
        /// <param name="raceId">Id rasy z <c>data/races/</c>, např. <c>elves</c>.</param>
        public PlayerSetup(int team, string raceId)
        {
            Team = team;
            RaceId = raceId ?? throw new ArgumentNullException(nameof(raceId));
        }

        /// <summary>Tým hráče.</summary>
        public int Team { get; }

        /// <summary>Id rasy hráče – určuje sadu 6 surovin a startovní suroviny.</summary>
        public string RaceId { get; }
    }
}
