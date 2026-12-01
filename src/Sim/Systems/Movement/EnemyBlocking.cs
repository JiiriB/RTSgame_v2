using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Stojící nepřátelé jako pevné překážky (úkol 3.4, „blokování tělem“):
    /// ořízne pohyb jdoucí jednotky tak, aby se do stojícího nepřítele nezanořila.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Proč nestačí odpuzování.</b> Odpuzování (<see cref="Separation"/>) je
    /// „měkké“: řeší jen část překryvu za krok a jeho délka je omezená.
    /// Jednotka jdoucí 0,3 dlaždice za krok by se do řady nepřátel zanořila
    /// rychleji, než ji odpuzování vytlačí, a tlak vlastního davu zezadu by ji
    /// mezerou mezi dvěma nepřáteli nakonec protlačil. Proto se pohyb vůči
    /// stojícím nepřátelům řeší „tvrdě“, stejně jako kolize s terénem
    /// (<see cref="TerrainCollision"/>): nová pozice nesmí být v překryvu.
    /// </para>
    /// <para>
    /// <b>Princip (posun s klouzáním, „slide“):</b>
    /// 1) Je cílová pozice v pořádku? Hotovo.
    /// 2) Jinak se z pohybu odečte složka směřující do nejvíc zasaženého
    ///    nepřítele – zbude pohyb po jeho tečně (jednotka po něm „sklouzne“).
    ///    Pohyb po tečně kružnice vzdálenost od středu nezmenšuje.
    /// 3) Když ani to nejde (např. klín mezi dvěma nepřáteli), jednotka
    ///    v tomto kroku zůstane stát.
    /// Pozice „v pořádku“ = k žádnému stojícímu nepříteli se nepřiblíží do
    /// překryvu. Pokud už v překryvu je (nepřítel zastavil na ní), smí se
    /// od něj vzdalovat – jinak by navždy uvízla.
    /// </para>
    /// <para>
    /// DETERMINISMUS: jen celočíselná aritmetika (porovnání druhých mocnin
    /// v surových jednotkách) a pevné pořadí průchodu mřížkou; při shodě
    /// zanoření vyhrává první nalezený nepřítel.
    /// </para>
    /// </remarks>
    internal static class EnemyBlocking
    {
        /// <summary>
        /// Vrátí pozici, kam se jednotka <paramref name="index"/> smí posunout
        /// z <paramref name="from"/> směrem k <paramref name="to"/>.
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu (mřížka sestavená z <see cref="NavigationRuntime.Positions"/>).</param>
        /// <param name="index">Index jdoucí jednotky.</param>
        /// <param name="from">Pozice před pohybem.</param>
        /// <param name="to">Požadovaná pozice (už ošetřená kolizí s terénem).</param>
        /// <param name="useSnapshot">
        /// True = pozice a stav překážek ze snímku na začátku fáze (odpuzování –
        /// výsledek pak nezávisí na pořadí); false = aktuální pozice (řízení,
        /// které jednotky posouvá postupně v pořadí ID).
        /// </param>
        /// <param name="reach">Jak daleko od <paramref name="from"/> hledat překážky (poloměr + největší poloměr + délka pohybu s rezervou).</param>
        public static FixVec2 Clip(World world, NavigationRuntime navigation, int index, FixVec2 from, FixVec2 to, bool useSnapshot, Fix reach)
        {
            if (to == from)
            {
                return to;
            }

            if (IsAllowed(world, navigation, index, from, to, useSnapshot, reach, out FixVec2 worstObstacle))
            {
                return to;
            }

            // Klouzání po nejvíc zasaženém nepříteli: odečti složku pohybu,
            // která míří do jeho středu (n = jednotkový vektor od nepřítele k nám).
            FixVec2 normalVector = from - worstObstacle;
            if (normalVector == FixVec2.Zero)
            {
                return from;
            }

            FixVec2 normal = normalVector.Normalized();
            FixVec2 movement = to - from;
            Fix into = FixVec2.Dot(movement, normal);
            if (into < Fix.Zero)
            {
                movement -= normal * into;
            }

            Entity self = world.Entities[index];
            FixVec2 slid = TerrainCollision.Move(world.Map, self.MovementIndex, navigation.IsAirLayer(self.MovementIndex), from, from + movement);
            return slid != from && IsAllowed(world, navigation, index, from, slid, useSnapshot, reach, out _)
                ? slid
                : from;
        }

        /// <summary>
        /// True, pokud se jednotka na pozici <paramref name="candidate"/> nezanoří
        /// do žádného stojícího nepřítele víc, než je zanořená na <paramref name="from"/>.
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu.</param>
        /// <param name="index">Index jdoucí jednotky.</param>
        /// <param name="from">Pozice před pohybem.</param>
        /// <param name="candidate">Zkoumaná nová pozice.</param>
        /// <param name="useSnapshot">Číst překážky ze snímku (viz <see cref="Clip"/>).</param>
        /// <param name="reach">Dosah hledání překážek od <paramref name="from"/>.</param>
        /// <param name="worstObstacle">Pozice nepřítele s největším zanořením (při false).</param>
        private static bool IsAllowed(World world, NavigationRuntime navigation, int index, FixVec2 from, FixVec2 candidate, bool useSnapshot, Fix reach, out FixVec2 worstObstacle)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            Entity self = entities[index];
            bool selfAir = navigation.IsAirLayer(self.MovementIndex);
            worstObstacle = FixVec2.Zero;
            long worstPenetration = 0;
            bool allowed = true;

            navigation.Grid.GetCellRange(from, reach, out int minX, out int minY, out int maxX, out int maxY);
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    foreach (int other in navigation.Grid.GetCell(cx, cy))
                    {
                        if (other == index)
                        {
                            continue;
                        }

                        Entity obstacle = entities[other];
                        bool standing = useSnapshot ? !navigation.Moving[other] : !obstacle.HasMoveTarget;
                        if (!standing
                            || navigation.IsAirLayer(obstacle.MovementIndex) != selfAir
                            || world.AreAllies(self.OwnerId, obstacle.OwnerId))
                        {
                            continue;
                        }

                        FixVec2 obstaclePosition = useSnapshot ? navigation.Positions[other] : obstacle.Position;
                        Fix minDistance = self.CollisionRadius + obstacle.CollisionRadius;
                        long minSquared = minDistance.Raw * minDistance.Raw;
                        long candidateSquared = Separation.RawLengthSquared(candidate - obstaclePosition);
                        if (candidateSquared >= minSquared
                            || candidateSquared >= Separation.RawLengthSquared(from - obstaclePosition))
                        {
                            // Mimo překryv, nebo se od nepřítele vzdaluje – v pořádku.
                            continue;
                        }

                        allowed = false;
                        long penetration = minSquared - candidateSquared;
                        if (penetration > worstPenetration)
                        {
                            worstPenetration = penetration;
                            worstObstacle = obstaclePosition;
                        }
                    }
                }
            }

            return allowed;
        }
    }
}
