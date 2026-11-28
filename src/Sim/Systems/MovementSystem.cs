using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems
{
    /// <summary>
    /// Systém pohybu: každý krok posune entity s cílem o jejich rychlost
    /// směrem k cíli. Po dosažení cíle entita zastaví.
    /// </summary>
    /// <remarks>
    /// <para>
    /// „Systém“ ve smyslu entity-component-system: bezstavová logika, která
    /// jednou za krok projde entity a upraví jejich data. Sám si nic nepamatuje –
    /// veškerý stav je ve <see cref="World"/>, takže ho snapshot zachytí celý.
    /// </para>
    /// <para>
    /// PROVIZORNÍ (do úkolu 3.2): přímočarý pohyb bez překážek a kolizí.
    /// </para>
    /// </remarks>
    public static class MovementSystem
    {
        /// <summary>Provede jeden krok pohybu všech entit.</summary>
        public static void Step(World world)
        {
            // DETERMINISMUS: entity se zpracují v pořadí EntityId. Teď na pořadí
            // nezáleží (pohyby jsou nezávislé), ale jakmile přibudou kolize,
            // výsledek bude záviset na tom, kdo se pohne dřív.
            foreach (Entity entity in world.Entities)
            {
                if (entity.HasMoveTarget)
                {
                    MoveTowardsTarget(entity);
                }
            }
        }

        /// <summary>
        /// Posune entitu o nejvýš <see cref="Entity.MoveSpeed"/> směrem k cíli.
        /// </summary>
        /// <remarks>
        /// Princip: pokud je cíl blíž než jeden krok, entita na cíl přímo
        /// „skočí“ a zastaví. Jinak se posune o směrový vektor délky 1
        /// vynásobený rychlostí.
        ///
        /// Proč ne vždy jen „pozice + směr · rychlost“: kvůli zaokrouhlení
        /// fixed-point by entita cíl skoro nikdy netrefila přesně a kmitala by
        /// kolem něj. Přichycení (snap) v posledním kroku tomu zabrání.
        /// Porovnává se druhá mocnina vzdálenosti s druhou mocninou rychlosti –
        /// bez odmocniny, přesně.
        /// </remarks>
        private static void MoveTowardsTarget(Entity entity)
        {
            FixVec2 toTarget = entity.MoveTarget - entity.Position;
            Fix speed = entity.MoveSpeed;

            if (toTarget.LengthSquared() <= speed * speed)
            {
                entity.Position = entity.MoveTarget;
                entity.ClearMoveTarget();
                return;
            }

            entity.Position += toTarget.Normalized() * speed;
        }
    }
}
