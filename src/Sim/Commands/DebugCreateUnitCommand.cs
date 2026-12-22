using System;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Ladicí příkaz: vytvoří jednotku zadaného typu pro libovolného hráče zápasu na
    /// nejbližším volném místě k bodu. Nic nestojí a limit populace nehlídá (jde tak
    /// vyzkoušet i stav „nad limitem“).
    /// </summary>
    public sealed class DebugCreateUnitCommand : DebugCommand
    {
        /// <summary>Do jaké vzdálenosti (dlaždice) se hledá volné místo.</summary>
        private const int MaxSearchRadius = 12;

        /// <summary>Vytvoří příkaz.</summary>
        /// <param name="playerId">Hráč, který příkaz vydal.</param>
        /// <param name="tick">Krok, ve kterém se příkaz vykoná.</param>
        /// <param name="unitTypeId">Typ jednotky.</param>
        /// <param name="ownerId">Komu bude patřit (i nepříteli – pro zkoušení souboje).</param>
        /// <param name="point">Kde má vzniknout.</param>
        public DebugCreateUnitCommand(int playerId, int tick, string unitTypeId, int ownerId, FixVec2 point)
            : base(playerId, tick)
        {
            UnitTypeId = unitTypeId ?? string.Empty;
            OwnerId = ownerId;
            Point = point;
        }

        /// <summary>Id typu jednotky.</summary>
        public string UnitTypeId { get; }

        /// <summary>Vlastník nové jednotky.</summary>
        public int OwnerId { get; }

        /// <summary>Požadované místo.</summary>
        public FixVec2 Point { get; }

        /// <summary>Typ existuje, vlastník v zápasu hraje a u bodu je volné místo.</summary>
        protected override bool AreParametersValid(World world)
        {
            return World.IsValidPlayer(OwnerId)
                && world.GetRace(OwnerId).Length > 0
                && !world.IsDefeated(OwnerId)
                && world.IsInsideWorld(Point)
                && world.Map.FindUnitType(UnitTypeId) is UnitDef type
                && FindPlace(world, type) != null;
        }

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            UnitDef type = world.Map.FindUnitType(UnitTypeId)!;
            world.CreateUnit(OwnerId, type, FindPlace(world, type)!.Value.Center);
        }

        /// <summary>
        /// Nejbližší prstenec dlaždic kolem bodu s volnou dlaždicí.
        /// DETERMINISMUS: pevné pořadí – prstence od středu, v nich řádky shora a zleva.
        /// </summary>
        private TileCoord? FindPlace(World world, UnitDef type)
        {
            int movement = world.Map.Movement.IndexOfMovement(type.MovementType);
            if (movement < 0)
            {
                return null;
            }

            TileCoord center = TileCoord.FromPosition(Point);
            for (int radius = 0; radius <= MaxSearchRadius; radius++)
            {
                for (int y = center.Y - radius; y <= center.Y + radius; y++)
                {
                    for (int x = center.X - radius; x <= center.X + radius; x++)
                    {
                        bool onRing = Math.Abs(x - center.X) == radius || Math.Abs(y - center.Y) == radius;
                        var tile = new TileCoord(x, y);
                        if (onRing && IsFree(world, type, movement, tile))
                        {
                            return tile;
                        }
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// Průchozí dlaždice bez objektu (letci objekty nevadí) a bez jednotky ve stejné
        /// vrstvě kolizí – ani ladění nesmí vyrobit trvalý překryv jednotek.
        /// </summary>
        private static bool IsFree(World world, UnitDef type, int movement, TileCoord tile)
        {
            bool walks = world.Map.Movement.MovementTypes[movement].UsesPathfinding;
            if (!world.Map.IsInside(tile) || !world.Map.IsPassable(movement, tile.X, tile.Y)
                || (walks && !world.IsAreaFree(tile, 1, 1)))
            {
                return false;
            }

            foreach (Entity other in world.Entities)
            {
                if (world.Map.Movement.MovementTypes[other.MovementIndex].UsesPathfinding != walks)
                {
                    continue;
                }

                FixVec2 offset = tile.Center - other.Position;
                long reach = type.CollisionRadius.Raw + other.CollisionRadius.Raw;
                if ((offset.X.Raw * offset.X.Raw) + (offset.Y.Raw * offset.Y.Raw) < reach * reach)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
