using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Combat
{
    /// <summary>
    /// Pravidlo „Cíle útoku“ z CLAUDE.md (úkol 5.1): kdo smí útočit na koho.
    /// Jediné místo, kde se pravidlo počítá – používá ho automatické hledání
    /// cíle i validace <see cref="Commands.AttackCommand"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Cíl je <b>letecký</b> (jednotka ve vrstvě letců), nebo <b>pozemní</b>
    /// (vše ostatní – pozemní, vodní a hybridní jednotky a všechny budovy):
    /// </para>
    /// <code>
    ///   útočník \ cíl     pozemní   letecký
    ///   ne-air, melee       ano       ne
    ///   ne-air, ranged      ano       ano
    ///   air,    melee       ne        ano
    ///   air,    ranged      ano       ano
    /// </code>
    /// <para>
    /// Tabulka se dá zapsat dvěma výrazy: <c>pozemní = ranged || !air</c>
    /// a <c>letecký = ranged || air</c>. Zblízka útočí jednotka jen na cíle
    /// ve „své“ vrstvě, na dálku na obě. Volitelná pole dat
    /// <c>can_target_air</c> / <c>can_target_ground</c> výsledek přepíšou.
    /// </para>
    /// <para>
    /// Kdo je letec: způsob pohybu bez hledání cesty (<c>uses_pathfinding: false</c>
    /// v <c>movement.json</c>) – stejné pravidlo, podle kterého má jednotka vlastní
    /// vrstvu kolizí. Kód tak nezná text „air“; nový létající způsob pohybu = změna dat.
    /// </para>
    /// </remarks>
    public static class TargetRules
    {
        /// <summary>
        /// Smí jednotka typu <paramref name="attacker"/> útočit na cíl?
        /// Jednotka s nulovým poškozením neútočí vůbec (nemá útok).
        /// Dostřel ani viditelnost se tu nekontrolují.
        /// </summary>
        /// <param name="attacker">Typ útočníka.</param>
        /// <param name="attackerIsAir">Je útočník letec?</param>
        /// <param name="targetIsAir">Je cíl letec? (Budovy nikdy.)</param>
        public static bool CanTarget(UnitDef attacker, bool attackerIsAir, bool targetIsAir)
        {
            if (attacker.Damage <= 0)
            {
                return false;
            }

            bool ranged = attacker.AttackStyle == AttackStyle.Ranged;
            return targetIsAir
                ? attacker.CanTargetAirOverride ?? (ranged || attackerIsAir)
                : attacker.CanTargetGroundOverride ?? (ranged || !attackerIsAir);
        }

        /// <summary>True, pokud způsob pohybu <paramref name="movementIndex"/> patří do vrstvy letců.</summary>
        public static bool IsAir(Map map, int movementIndex)
        {
            return !map.Movement.MovementTypes[movementIndex].UsesPathfinding;
        }

        /// <summary>Smí jednotka <paramref name="attacker"/> útočit na jednotku <paramref name="target"/>? (Bez kontroly vlastníka a dostřelu.)</summary>
        public static bool CanTargetUnit(Map map, Entity attacker, Entity target)
        {
            return attacker.UnitType != null && target.Combatant != null
                && CanTarget(attacker.UnitType, IsAir(map, attacker.MovementIndex), IsAir(map, target.MovementIndex));
        }

        /// <summary>Smí jednotka <paramref name="attacker"/> útočit na budovu? Budova je vždy pozemní cíl.</summary>
        public static bool CanTargetBuilding(Map map, Entity attacker)
        {
            return attacker.UnitType != null && CanTarget(attacker.UnitType, IsAir(map, attacker.MovementIndex), targetIsAir: false);
        }
    }
}
