using System;
using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Commands
{
    /// <summary>Pomůcka příkazů: výběr jednotek hráče v pevném pořadí.</summary>
    internal static class CommandUnits
    {
        /// <summary>
        /// Vrátí existující jednotky hráče <paramref name="playerId"/> z výběru
        /// <paramref name="ids"/>, které splňují <paramref name="filter"/> –
        /// seřazené podle ID a bez duplicit.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: výsledek nesmí záviset na pořadí, ve kterém hráč jednotky
        /// označil (kdo dřív, ten dřív si volí místo u stavby nebo ložiska).
        /// </remarks>
        public static List<Entity> SortedOwn(World world, IReadOnlyList<EntityId> ids, int playerId, Func<Entity, bool> filter)
        {
            var sortedIds = new int[ids.Count];
            for (int i = 0; i < sortedIds.Length; i++)
            {
                sortedIds[i] = ids[i].Value;
            }

            Array.Sort(sortedIds);
            var result = new List<Entity>(sortedIds.Length);
            for (int i = 0; i < sortedIds.Length; i++)
            {
                if ((i == 0 || sortedIds[i] != sortedIds[i - 1])
                    && world.TryGetEntity(new EntityId(sortedIds[i]), out Entity? unit)
                    && unit.OwnerId == playerId
                    && filter(unit))
                {
                    result.Add(unit);
                }
            }

            return result;
        }

        /// <summary>Kopie seznamu ID (Command je neměnný, volající může svůj seznam dál měnit).</summary>
        public static EntityId[] Copy(IReadOnlyList<EntityId> ids)
        {
            if (ids == null)
            {
                throw new ArgumentNullException(nameof(ids));
            }

            var copy = new EntityId[ids.Count];
            for (int i = 0; i < copy.Length; i++)
            {
                copy[i] = ids[i];
            }

            return copy;
        }
    }
}
