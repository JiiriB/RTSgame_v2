using System;
using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Pomocník pro testy pohybu davu (úkol 5.0): rozestavění jednotek, rozkaz
    /// a krokování s měřením – kolik kroků trvalo, než se všichni zastavili,
    /// a nejdelší souvislé zablokování jedné jednotky.
    /// </summary>
    /// <remarks>
    /// Měří jen čtením stavu (pozice, rozkaz) – do simulace nijak nezasahuje,
    /// takže test ověřuje přesně to chování, které poběží ve hře.
    /// </remarks>
    public sealed class CrowdRun
    {
        /// <summary>Jednotka je v kroku „zablokovaná“, když postoupila o méně než 1/N své rychlosti.</summary>
        private const int BlockedSpeedDivisor = 4;

        private readonly List<ulong>? hashes;

        /// <summary>Délka současného zablokování každé jednotky (jen pro vyhledávání).</summary>
        private readonly Dictionary<EntityId, int> streaks = new Dictionary<EntityId, int>();

        /// <summary>Vytvoří běh na mapě se seedem.</summary>
        /// <param name="map">Mapa.</param>
        /// <param name="seed">Seed simulace.</param>
        /// <param name="recordHashes">True = po každém kroku zapsat hash stavu (test determinismu).</param>
        public CrowdRun(Map map, ulong seed, bool recordHashes = false)
        {
            Simulation = new Simulation(seed, map);
            hashes = recordHashes ? new List<ulong>() : null;
        }

        /// <summary>Simulace běhu.</summary>
        public Simulation Simulation { get; }

        /// <summary>Svět simulace.</summary>
        public World World => Simulation.World;

        /// <summary>Hash po každém kroku (jen s <c>recordHashes</c>).</summary>
        public IReadOnlyList<ulong> Hashes => hashes ?? (IReadOnlyList<ulong>)Array.Empty<ulong>();

        /// <summary>Kolik kroků proběhlo.</summary>
        public int Ticks { get; private set; }

        /// <summary>Nejdelší souvislé zablokování jedné jdoucí jednotky (kroky).</summary>
        public int LongestBlockedStreak { get; private set; }

        /// <summary>Součet kroků, kdy jdoucí jednotka stála zablokovaná (jednotka-kroky).</summary>
        public long BlockedUnitTicks { get; private set; }

        /// <summary>
        /// Kolikrát některá jednotka začala uhýbat spoluhráči blíž k cíli
        /// (úkol 5.0 A – <see cref="Entity.YieldingToUnit"/> se změnilo z 0).
        /// </summary>
        public int GroupYieldActivations { get; private set; }

        /// <summary>Volá se po každém kroku (kontroly testu v průběhu běhu), nebo null.</summary>
        public Action<World>? AfterStep { get; set; }

        /// <summary>
        /// Rozestaví <paramref name="count"/> jednotek typu <paramref name="unit"/>
        /// na středy průchozích dlaždic po čtvercových prstencích kolem <paramref name="center"/>.
        /// </summary>
        public List<Entity> Spawn(int owner, UnitDef unit, TileCoord center, int count)
        {
            var units = new List<Entity>(count);
            Map map = World.Map;
            int movement = map.Movement.IndexOfMovement(unit.MovementType);
            for (int r = 0; units.Count < count; r++)
            {
                for (int dy = -r; dy <= r && units.Count < count; dy++)
                {
                    for (int dx = -r; dx <= r && units.Count < count; dx++)
                    {
                        int x = center.X + dx;
                        int y = center.Y + dy;
                        if ((Math.Abs(dx) == r || Math.Abs(dy) == r) && map.IsInside(x, y) && map.IsPassable(movement, x, y))
                        {
                            units.Add(World.CreateUnit(owner, unit, new TileCoord(x, y).Center));
                        }
                    }
                }
            }

            return units;
        }

        /// <summary>Vydá MoveCommand pro jednotky a provede jeden krok.</summary>
        public void Order(int player, List<Entity> units, FixVec2 target)
        {
            var ids = new EntityId[units.Count];
            for (int i = 0; i < ids.Length; i++)
            {
                ids[i] = units[i].Id;
            }

            Step(new Command[] { new MoveCommand(player, World.CurrentTick, ids, target) });
        }

        /// <summary>Krokuje, dokud má některá jednotka rozkaz, nejvýš <paramref name="maxTicks"/> kroků.</summary>
        /// <returns>True, když se všechny jednotky zastavily.</returns>
        public bool RunUntilIdle(int maxTicks)
        {
            int limit = Ticks + maxTicks;
            while (Ticks < limit && AnyMoving())
            {
                Step(Array.Empty<Command>());
            }

            return !AnyMoving();
        }

        /// <summary>Jednotky, které mají pořád rozkaz (uvízlé), seřazené podle ID.</summary>
        public List<Entity> StillMoving()
        {
            var result = new List<Entity>();
            foreach (Entity entity in World.Entities)
            {
                if (entity.HasMoveTarget)
                {
                    result.Add(entity);
                }
            }

            return result;
        }

        /// <summary>Největší vzdálenost jednotky ze seznamu od bodu (v dlaždicích, Fix).</summary>
        public static Fix FarthestFrom(IEnumerable<Entity> units, FixVec2 point)
        {
            Fix farthest = Fix.Zero;
            foreach (Entity unit in units)
            {
                farthest = Fix.Max(farthest, FixVec2.Distance(unit.Position, point));
            }

            return farthest;
        }

        private bool AnyMoving()
        {
            foreach (Entity entity in World.Entities)
            {
                if (entity.HasMoveTarget)
                {
                    return true;
                }
            }

            return false;
        }

        private void Step(IReadOnlyList<Command> commands)
        {
            IReadOnlyList<Entity> entities = World.Entities;
            var before = new FixVec2[entities.Count];
            var moving = new bool[entities.Count];
            var yielding = new bool[entities.Count];
            for (int i = 0; i < entities.Count; i++)
            {
                before[i] = entities[i].Position;
                moving[i] = entities[i].HasMoveTarget;
                yielding[i] = entities[i].YieldingToUnit != 0;
            }

            Simulation.Step(commands);
            Ticks++;
            hashes?.Add(World.ComputeHash());

            for (int i = 0; i < before.Length && i < entities.Count; i++)
            {
                Entity unit = entities[i];
                bool blocked = moving[i] && unit.HasMoveTarget
                    && FixVec2.Distance(before[i], unit.Position) * BlockedSpeedDivisor < unit.MoveSpeed;
                streaks.TryGetValue(unit.Id, out int streak);
                streak = blocked ? streak + 1 : 0;
                streaks[unit.Id] = streak;
                if (blocked)
                {
                    BlockedUnitTicks++;
                }

                LongestBlockedStreak = Math.Max(LongestBlockedStreak, streak);
                if (!yielding[i] && unit.YieldingToUnit != 0)
                {
                    GroupYieldActivations++;
                }
            }

            AfterStep?.Invoke(World);
        }
    }
}
