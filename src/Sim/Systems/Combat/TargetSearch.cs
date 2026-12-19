using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Movement;

namespace Rts.Sim.Systems.Combat
{
    /// <summary>
    /// Automatické vyhledání cíle (úkol 5.1, od 5.3 i pro útok za pohybu): bojová
    /// jednotka hledá nepřítele, na kterého smí útočit, v dohledu a v limitu
    /// pronásledování od svého hlídaného místa (stojící jednotka) nebo od místa
    /// zpozorování (útok za pohybu).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Kandidát</b> musí být: nepřítel (jiný tým), viditelný pro tým útočníka
    /// (jen to, co tým vidí – AI ani jednotky nepodvádějí), povolený pravidlem
    /// „Cíle útoku“ (<see cref="TargetRules"/>), v dohledu útočníka a nejvýš
    /// limitu od hlídaného místa (<see cref="Data.CombatRules.AutoChaseDistance"/>,
    /// u útoku za pohybu <see cref="Data.CombatRules.AttackMoveChaseDistance"/>).
    /// </para>
    /// <para>
    /// <b>Proč limit už při výběru</b> (ne jen při pronásledování): kdyby si
    /// jednotka vybrala cíl za limitem, došla by k limitu, vzdala to, vrátila
    /// se – a hned si cíl vybrala znovu. Kmitala by navždy. S limitem při výběru
    /// se po návratu za limitem nic nenajde a jednotka zůstane stát.
    /// </para>
    /// <para>
    /// <b>Pořadí (PROVIZORNÍ, úkol 5.3, rozhodnuto 12/2026 pro automatický útok
    /// i útok za pohybu):</b> 1) nepřátelé, kteří útočí na jednotku hledajícího týmu
    /// (vlastní či spojeneckou jednotku nebo budovu) – jednotka se nejdřív brání;
    /// 2) ostatní jednotky; v obou skupinách nejbližší; 3) budova jen tehdy, když
    /// žádná jednotka není. DETERMINISMUS: pořadí je úplné – (skupina, vzdálenost,
    /// <see cref="EntityId"/>) se porovnává lexikograficky, takže výsledek nezávisí
    /// na pořadí buněk mřížky.
    /// </para>
    /// <para>
    /// „Útočí“ = jednotka má cíl útoku (i seslání, i během přiblížení). Hledající tým
    /// to smí vědět: útočník je vidět (jinak by nebyl kandidát) a to, na koho jde,
    /// je pozorovatelné chování, ne skrytá informace.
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
        /// <summary>Skupina pořadí: nepřítel, který útočí na náš tým (má přednost).</summary>
        private const int AttackerRank = 0;

        /// <summary>Skupina pořadí: ostatní nepřátelské jednotky.</summary>
        private const int OtherUnitRank = 1;

        /// <summary>
        /// Najde cíl pro jednotku <paramref name="attacker"/> s hlídaným místem
        /// <paramref name="guard"/>.
        /// </summary>
        /// <param name="world">Svět (mřížka souboje musí být postavená pro tento krok).</param>
        /// <param name="attacker">Útočník (má typ z dat).</param>
        /// <param name="guard">Hlídané místo – limit pronásledování se měří od něj.</param>
        /// <param name="leash">
        /// Limit vzdálenosti cíle od <paramref name="guard"/>, nebo null = bez limitu (jen
        /// dohled). Útok za pohybu limit při výběru nepoužívá – měří, jak daleko jednotka
        /// sama odejde od místa zpozorování.
        /// </param>
        /// <param name="ignored">Cíl, který se přeskočí, pokud sám neútočí na tým útočníka (útok za pohybu), jinak <see cref="EntityId.None"/>.</param>
        /// <param name="targetId">Nalezený cíl.</param>
        /// <param name="targetPosition">Střed cíle (jednotky, nebo obdélníku budovy).</param>
        /// <returns>True, pokud se cíl našel.</returns>
        public static bool TryFind(World world, Entity attacker, FixVec2 guard, Fix? leash, EntityId ignored, out EntityId targetId, out FixVec2 targetPosition)
        {
            if (TryFindUnit(world, attacker, guard, leash, ignored, out targetId, out targetPosition))
            {
                return true;
            }

            return TryFindBuilding(world, attacker, guard, leash, ignored, out targetId, out targetPosition);
        }

        /// <summary>Nejbližší vhodná nepřátelská jednotka (viz popis třídy).</summary>
        private static bool TryFindUnit(World world, Entity attacker, FixVec2 guard, Fix? leash, EntityId ignored, out EntityId targetId, out FixVec2 targetPosition)
        {
            NavigationRuntime navigation = world.Navigation;
            IReadOnlyList<Entity> entities = world.Entities;
            Fix sight = attacker.SightRange;
            int team = world.TeamOf(attacker.OwnerId);

            Entity? best = null;
            int bestRank = int.MaxValue;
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
                        if (distance > sight.Raw * sight.Raw
                            || (leash.HasValue && !CombatGeometry.IsWithin(guard, other.Position, leash.Value)))
                        {
                            continue;
                        }

                        // DETERMINISMUS: (skupina, vzdálenost, ID) lexikograficky – úplné pořadí.
                        bool attacking = IsAttackingTeam(world, attacker.OwnerId, other);
                        if (other.Id == ignored && !attacking)
                        {
                            continue;
                        }

                        int rank = attacking ? AttackerRank : OtherUnitRank;
                        if (rank < bestRank
                            || (rank == bestRank && (distance < bestDistance
                                || (distance == bestDistance && best != null && other.Id.Value < best.Id.Value))))
                        {
                            best = other;
                            bestRank = rank;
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
        private static bool TryFindBuilding(World world, Entity attacker, FixVec2 guard, Fix? leash, EntityId ignored, out EntityId targetId, out FixVec2 targetPosition)
        {
            targetId = EntityId.None;
            targetPosition = FixVec2.Zero;
            if (!TargetRules.CanTargetBuilding(world.Map, attacker))
            {
                return false;
            }

            Fix sight = attacker.SightRange;
            int team = world.TeamOf(attacker.OwnerId);
            long bestDistance = long.MaxValue;

            // DETERMINISMUS: budovy v pořadí ID a nahrazení jen ostře bližší → shodu vyhrává nižší ID.
            foreach (Building building in world.Buildings)
            {
                if (!building.IsPlaced || building.Id == ignored || world.AreAllies(attacker.OwnerId, building.OwnerId))
                {
                    continue;
                }

                long distance = CombatGeometry.DistanceSquaredToRectRaw(attacker.Position, building.Origin, building.Width, building.Height);
                if (distance > sight.Raw * sight.Raw || distance >= bestDistance
                    || (leash.HasValue && CombatGeometry.DistanceSquaredToRectRaw(guard, building.Origin, building.Width, building.Height) > leash.Value.Raw * leash.Value.Raw)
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
        /// Útočí nepřátelská jednotka <paramref name="enemy"/> na jednotku nebo budovu
        /// týmu hráče <paramref name="playerId"/> (její cíl patří jemu nebo spojenci)?
        /// </summary>
        internal static bool IsAttackingTeam(World world, int playerId, Entity enemy)
        {
            Combatant? combatant = enemy.Combatant;
            if (combatant == null || !combatant.HasTarget)
            {
                return false;
            }

            if (world.TryGetEntity(combatant.TargetId, out Entity? victim))
            {
                return world.AreAllies(playerId, victim.OwnerId);
            }

            return world.TryGetBuilding(combatant.TargetId, out Building? building) && world.AreAllies(playerId, building.OwnerId);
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
