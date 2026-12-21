using System.Collections.Generic;
using System.Globalization;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems
{
    /// <summary>
    /// Pravidla konce zápasu (úkol 5.1, rozhodnuto 12/2026): hráč, který přijde
    /// o všechny budovy, prohrává; tým prohrává, když jsou poražení všichni jeho
    /// hráči; zápas končí, když zbude nejvýš jeden tým.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Co je budova:</b> jakákoli budova hráče – hotová, rozestavěná i základy
    /// (rozhodnuto 12/2026). Hráč, který si právě založil novou budovu, tedy ještě
    /// neprohrál.
    /// </para>
    /// <para>
    /// <b>Koho se prohra týká:</b> jen hráčů, kteří někdy budovu měli
    /// (<see cref="World.HadBuilding"/>). Ve hře má každý hráč od startu hlavní
    /// budovu; hráč bez budov od začátku (testy pohybu a těžby) neprohrává.
    /// </para>
    /// <para>
    /// <b>Poražený hráč:</b> všechny jeho jednotky zaniknou (rozhodnuto 12/2026).
    /// Fronty výroby už nemá (nemá budovy). Suroviny mu zůstanou ve stavu, ale
    /// nemá je na co použít.
    /// </para>
    /// <para>
    /// Odchod hráče ze zápasu (<c>PlayerLeftCommand</c>, převod jednotek na
    /// spoluhráče) je jiné pravidlo z CLAUDE.md a přijde s multiplayerem.
    /// </para>
    /// <para>
    /// DETERMINISMUS: hráči v pořadí PlayerId, žádné slovníky.
    /// </para>
    /// </remarks>
    public static class MatchRules
    {
        /// <summary>
        /// Krok pravidel zápasu: zjistí nově poražené hráče, odstraní jejich jednotky
        /// a případně ukončí zápas. Volá ho <see cref="Simulation.Step"/> po výrobě
        /// a před viditelností (jednotky poraženého tak zmizí i z dohledu v tomtéž kroku).
        /// </summary>
        public static void Step(World world)
        {
            if (world.IsMatchOver)
            {
                return;
            }

            List<int>? newlyDefeated = null;
            for (int player = 0; player < Map.MaxPlayers; player++)
            {
                if (world.HadBuilding(player) && !world.IsDefeated(player) && !OwnsAnyBuilding(world, player))
                {
                    (newlyDefeated ??= new List<int>()).Add(player);
                }
            }

            if (newlyDefeated == null)
            {
                return;
            }

            foreach (int player in newlyDefeated)
            {
                world.MarkDefeated(player);
                world.RemoveEntities(entity => entity.OwnerId == player);
                NotifyParticipants(world, NotificationKind.PlayerDefeated, "Hráč {0} přišel o všechny budovy a prohrál.", player.ToString(CultureInfo.InvariantCulture));
            }

            CheckMatchEnd(world);
        }

        /// <summary>
        /// Zápas končí, když z týmů, které se zápasu účastní (jejich hráči měli budovy),
        /// zbude nejvýš jeden s neporaženým hráčem. Vítěz = ten tým; žádný = remíza
        /// (všichni poslední hráči prohráli ve stejném kroku).
        /// </summary>
        private static void CheckMatchEnd(World world)
        {
            var participating = new bool[Map.MaxPlayers];
            var alive = new bool[Map.MaxPlayers];
            for (int player = 0; player < Map.MaxPlayers; player++)
            {
                if (!world.HadBuilding(player))
                {
                    continue;
                }

                int team = world.TeamOf(player);
                participating[team] = true;
                if (!world.IsDefeated(player))
                {
                    alive[team] = true;
                }
            }

            int participatingCount = 0;
            int aliveCount = 0;
            int lastAlive = World.NoTeam;
            for (int team = 0; team < Map.MaxPlayers; team++)
            {
                participatingCount += participating[team] ? 1 : 0;
                if (alive[team])
                {
                    aliveCount++;
                    lastAlive = team;
                }
            }

            // Zápas s jediným týmem (testy, později hra „proti ničemu“) nekončí nikdy.
            if (participatingCount < 2 || aliveCount > 1)
            {
                return;
            }

            world.IsMatchOver = true;
            world.WinningTeam = lastAlive;
            for (int player = 0; player < Map.MaxPlayers; player++)
            {
                if (!world.HadBuilding(player))
                {
                    continue;
                }

                bool won = world.TeamOf(player) == lastAlive;
                world.Notify(player, won ? NotificationKind.MatchWon : NotificationKind.MatchLost, won ? "Vítězství!" : "Porážka.");
            }
        }

        /// <summary>Má hráč aspoň jednu budovu (i rozestavěnou nebo základy)?</summary>
        private static bool OwnsAnyBuilding(World world, int player)
        {
            foreach (Building building in world.Buildings)
            {
                if (building.OwnerId == player)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Pošle hlášku všem hráčům, kteří se zápasu účastní.</summary>
        private static void NotifyParticipants(World world, NotificationKind kind, string template, params string[] arguments)
        {
            for (int player = 0; player < Map.MaxPlayers; player++)
            {
                if (world.HadBuilding(player))
                {
                    world.Notify(player, kind, template, arguments);
                }
            }
        }
    }
}
