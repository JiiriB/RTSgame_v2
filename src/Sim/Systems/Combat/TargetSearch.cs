using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Movement;

namespace Rts.Sim.Systems.Combat
{
    /// <summary>
    /// Automatické vyhledání cíle (úkol 5.1): stojící bojová jednotka hledá
    /// nepřítele, na kterého smí útočit, v dohledu a v limitu pronásledování
    /// od svého hlídaného místa.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Kandidát</b> musí být: nepřítel (jiný tým), viditelný pro tým útočníka
    /// (jen to, co tým vidí – AI ani jednotky nepodvádějí), povolený pravidlem
    /// „Cíle útoku“ (<see cref="TargetRules"/>), v dohledu útočníka a nejvýš
    /// <see cref="Data.CombatRules.AutoChaseDistance"/> od hlídaného místa.
    /// </para>
    /// <para>
    /// <b>Proč limit už při výběru</b> (ne jen při pronásledování): kdyby si
    /// jednotka vybrala cíl za limitem, došla by k limitu, vzdala to, vrátila
    /// se – a hned si cíl vybrala znovu. Kmitala by navždy. S limitem při výběru
    /// se po návratu za limitem nic nenajde a jednotka zůstane stát.
    /// </para>
    /// <para>
    /// <b>Pořadí (PROVIZORNÍ):</b> nejbližší jednotka; budova jen tehdy, když
    /// žádná jednotka není. Podrobnější priority (nejdřív ten, kdo útočí)
    /// přinese úkol 5.3. DETERMINISMUS: shodu vzdáleností rozhoduje nižší
    /// <see cref="EntityId"/> – výsledek nezávisí na pořadí buněk mřížky.
    /// </para>
    /// <para>
    /// VÝKON: jednotky se hledají přes prostorovou mřížku
    /// (<see cref="NavigationRuntime.CombatGrid"/>) – jen buňky v dohledu, ne
    /// všech 1 600 jednotek. Budovy se procházejí všechny, ale jen když v dohledu
    /// není žádná jednotka (a budov je řádově méně).
    /// </para>
    /// </remarks>
    internal static class TargetSearch
    {
        /// <summary>
        /// Najde cíl pro jednotku <paramref name="attacker"/> s hlídaným místem
        /// <paramref name="guard"/>.
        /// </summary>
        /// <param name="world">Svět (mřížka souboje musí být postavená pro tento krok).</param>
        /// <param name="attacker">Útočník (má typ z dat).</param>
        /// <param name="guard">Hlídané místo – limit pronásledování se měří od něj.</param>
        /// <param name="targetId">Nalezený cíl.</param>
        /// <param name="targetPosition">Střed cíle (jednotky, nebo obdélníku budovy).</param>
        /// <returns>True, pokud se cíl našel.</returns>
        public static bool TryFind(World world, Entity attacker, FixVec2 guard, out EntityId targetId, out FixVec2 targetPosition)
        {
            if (TryFindUnit(world, attacker, guard, out targetId, out targetPosition))
            {
                return true;
            }

            return TryFindBuilding(world, attacker, guard, out targetId, out targetPosition);
        }

        /// <summary>Nejbližší vhodná nepřátelská jednotka (viz popis třídy).</summary>
        private static bool TryFindUnit(World world, Entity attacker, FixVec2 guard, out EntityId targetId, out FixVec2 targetPosition)
        {
            NavigationRuntime navigation = world.Navigation;
            IReadOnlyList<Entity> entities = world.Entities;
            Fix sight = attacker.SightRange;
            Fix leash = world.Map.Combat.AutoChaseDistance;
            int team = world.TeamOf(attacker.OwnerId);

            Entity? best = null;
            long bestDistance = long.MaxValue;
            navigation.CombatGrid.GetCellRange(attacker.Position, sight, out int minX, out int minY, out int maxX, out int maxY);
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    foreach (int index in navigation.CombatGrid.GetCell(cx, cy))
                    {
                        Entity other = entities[index];
                        if (!IsCandidate(world, attacker, other, team))
                        {
                            continue;
                        }

                        long distance = CombatGeometry.DistanceSquaredRaw(attacker.Position, other.Position);
                        if (distance > sight.Raw * sight.Raw || !CombatGeometry.IsWithin(guard, other.Position, leash))
                        {
                            continue;
                        }

                        // DETERMINISMUS: při shodě vzdálenosti vyhrává nižší ID.
                        if (distance < bestDistance || (distance == bestDistance && best != null && other.Id.Value < best.Id.Value))
                        {
                            best = other;
                            bestDistance = distance;
                        }
                    }
                }
            }

            targetId = best?.Id ?? EntityId.None;
            targetPosition = best?.Position ?? FixVec2.Zero;
            return best != null;
        }

        /// <summary>Nejbližší vhodná nepřátelská budova (jen když žádná jednotka není).</summary>
        private static bool TryFindBuilding(World world, Entity attacker, FixVec2 guard, out EntityId targetId, out FixVec2 targetPosition)
        {
            targetId = EntityId.None;
            targetPosition = FixVec2.Zero;
            if (!TargetRules.CanTargetBuilding(world.Map, attacker))
            {
                return false;
            }

            Fix sight = attacker.SightRange;
            Fix leash = world.Map.Combat.AutoChaseDistance;
            int team = world.TeamOf(attacker.OwnerId);
            long bestDistance = long.MaxValue;

            // DETERMINISMUS: budovy v pořadí ID a nahrazení jen ostře bližší → shodu vyhrává nižší ID.
            foreach (Building building in world.Buildings)
            {
                if (!building.IsPlaced || world.AreAllies(attacker.OwnerId, building.OwnerId))
                {
                    continue;
                }

                long distance = CombatGeometry.DistanceSquaredToRectRaw(attacker.Position, building.Origin, building.Width, building.Height);
                if (distance > sight.Raw * sight.Raw || distance >= bestDistance
                    || CombatGeometry.DistanceSquaredToRectRaw(guard, building.Origin, building.Width, building.Height) > leash.Raw * leash.Raw
                    || !world.IsAnyTileVisible(team, building.Origin, building.Width, building.Height))
                {
                    continue;
                }

                bestDistance = distance;
                targetId = building.Id;
                targetPosition = CombatGeometry.RectCenter(building.Origin, building.Width, building.Height);
            }

            return targetId.IsValid;
        }

        /// <summary>
        /// Smí <paramref name="attacker"/> útočit na jednotku <paramref name="other"/>?
        /// Nepřítel, živý, viditelný pro tým <paramref name="team"/>, povolený pravidlem cílů.
        /// </summary>
        internal static bool IsCandidate(World world, Entity attacker, Entity other, int team)
        {
            return other.Combatant != null
                && other.Combatant.Hp > Fix.Zero
                && !world.AreAllies(attacker.OwnerId, other.OwnerId)
                && IsVisibleTo(world, team, other)
                && TargetRules.CanTargetUnit(world.Map, attacker, other);
        }

        /// <summary>Vidí tým <paramref name="team"/> jednotku <paramref name="unit"/>? (Dlaždice, na které stojí, je v jeho dohledu.)</summary>
        internal static bool IsVisibleTo(World world, int team, Entity unit)
        {
            TileCoord tile = TileCoord.FromPosition(unit.Position);
            return world.Fog.IsVisible(team, (tile.Y * world.Map.Width) + tile.X);
        }
    }
}
