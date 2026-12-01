using System.IO;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Skupina jednotek, které jdou ke stejnému cíli po jednom společném
    /// flow fieldu. Ve stavu je jen to, z čeho jde pole kdykoli spočítat
    /// znovu: způsob pohybu, cílové dlaždice a limit ceny (kam až pole sahá).
    /// Samotné pole je odvozená data (cache), do hashe ani snapshotu nepatří.
    /// </summary>
    /// <remarks>
    /// Jednotky se na skupinu odkazují jen číslem (<see cref="Entity.MoveGroupId"/>),
    /// ne odkazem na objekt (CLAUDE.md, sekce 2 „Serializovatelný stav“).
    /// Skupinu, na kterou už žádná jednotka neukazuje, svět na konci kroku smaže.
    /// </remarks>
    public sealed class MoveGroup
    {
        /// <summary>Vytvoří skupinu. Volá jen <see cref="World"/>.</summary>
        internal MoveGroup(int id, int movementIndex, TileCoord requestedGoal, TileCoord goal, long costLimit)
        {
            Id = id;
            MovementIndex = movementIndex;
            RequestedGoal = requestedGoal;
            Goal = goal;
            CostLimit = costLimit;
        }

        /// <summary>Číslo skupiny (z řady čísel rozkazů světa, vždy &gt; 0).</summary>
        public int Id { get; }

        /// <summary>Způsob pohybu všech jednotek skupiny (index do tabulky pohybu).</summary>
        public int MovementIndex { get; }

        /// <summary>Dlaždice, kterou hráč zadal jako cíl.</summary>
        public TileCoord RequestedGoal { get; }

        /// <summary>
        /// Skutečný cíl pole – <see cref="RequestedGoal"/>, nebo nejbližší
        /// dosažitelná dlaždice, když zadaný cíl dosažitelný není.
        /// </summary>
        public TileCoord Goal { get; }

        /// <summary>
        /// Limit ceny zkráceného flow fieldu (<see cref="Systems.Pathfinding.FlowField.CostLimit"/>):
        /// pole zná cestu právě z dlaždic s cenou ≤ tento limit.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: limit vznikl z pozic jednotek v okamžiku rozkazu, které
        /// po načtení hry už neznáme. Bez něj by přepočítané pole mělo jinou
        /// velikost – jednotka na jeho okraji by v původní hře šla po poli
        /// a v načtené přešla na A* (nebo naopak) = desync. Proto je ve stavu.
        /// </remarks>
        public long CostLimit { get; }

        /// <summary>Přidá skupinu do hashe stavu (stejné pořadí polí jako <see cref="WriteTo"/>).</summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(Id);
            hasher.Add(MovementIndex);
            hasher.Add(RequestedGoal.X);
            hasher.Add(RequestedGoal.Y);
            hasher.Add(Goal.X);
            hasher.Add(Goal.Y);
            hasher.Add(CostLimit);
        }

        /// <summary>Zapíše skupinu do snapshotu.</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(Id);
            writer.Write(MovementIndex);
            writer.Write(RequestedGoal.X);
            writer.Write(RequestedGoal.Y);
            writer.Write(Goal.X);
            writer.Write(Goal.Y);
            writer.Write(CostLimit);
        }

        /// <summary>
        /// Načte skupinu ze snapshotu a ověří, že dává smysl na dané mapě
        /// (z poškozených dat by se flow field spočítat nedal).
        /// </summary>
        /// <exception cref="InvalidDataException">Pro neplatná data.</exception>
        internal static MoveGroup ReadFrom(BinaryReader reader, Map map)
        {
            int id = reader.ReadInt32();
            int movementIndex = reader.ReadInt32();
            var requested = new TileCoord(reader.ReadInt32(), reader.ReadInt32());
            var goal = new TileCoord(reader.ReadInt32(), reader.ReadInt32());
            long costLimit = reader.ReadInt64();

            bool valid = id > 0
                && movementIndex >= 0
                && movementIndex < map.Movement.MovementTypes.Count
                && map.Movement.MovementTypes[movementIndex].UsesPathfinding
                && map.IsInside(requested)
                && map.IsInside(goal)
                && map.IsPassable(movementIndex, goal.X, goal.Y)
                && costLimit >= 0;

            if (!valid)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatnou skupinu pohybu " + id + ".");
            }

            return new MoveGroup(id, movementIndex, requested, goal, costLimit);
        }
    }
}
