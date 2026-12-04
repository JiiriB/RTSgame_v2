using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Tvrdé kolize mezi jednotkami: ořízne pohyb jednotky tak, aby se do
    /// jiné jednotky nezanořila (úkoly 3.4 a 3.5).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Proč nestačí odpuzování.</b> Odpuzování (<see cref="Separation"/>) je
    /// „měkké“: řeší jen část překryvu za krok a jeho délka je omezená. Jednotka
    /// jdoucí 0,3 dlaždice za krok by se do jiné zanořila rychleji, než ji
    /// odpuzování vytlačí, a tlak davu by ji mezerou nakonec protlačil – vznikaly
    /// by nepřirozeně husté shluky (CLAUDE.md: „žádné trvalé překrývání“).
    /// Proto se pohyb řeší tvrdě, stejně jako kolize s terénem
    /// (<see cref="TerrainCollision"/>): nová pozice nesmí být v (větším) překryvu.
    /// </para>
    /// <para>
    /// <b>Dva režimy</b> (<see cref="BlockingMode"/>):
    /// <list type="bullet">
    /// <item><see cref="BlockingMode.AllUnitsCurrent"/> – řízení a uhýbání:
    /// překážkou je KAŽDÁ jednotka ve stejné vrstvě, na své aktuální pozici.
    /// Jdoucí jednotka tak před spojencem, který ještě neuhnul, zpomalí –
    /// a pošle mu žádost o uhnutí (<see cref="YieldPass"/>).</item>
    /// <item><see cref="BlockingMode.ReturnHome"/> – návrat na stanoviště
    /// (viz <see cref="HomeReturn"/>).</item>
    /// </list>
    /// </para>
    /// <para>
    /// <b>Princip (posun s klouzáním, „slide“):</b>
    /// 1) Je cílová pozice v pořádku? Hotovo.
    /// 2) Jinak se z pohybu odečte složka směřující do nejvíc zasažené
    ///    jednotky – zbude pohyb po její tečně (jednotka po ní „sklouzne“).
    /// 3) Když ani to nejde (např. klín mezi dvěma jednotkami), jednotka
    ///    v tomto kroku zůstane stát.
    /// Pozice „v pořádku“ = k žádné překážce se nepřiblíží do překryvu. Pokud
    /// už v překryvu je, smí se od ní vzdalovat – jinak by navždy uvízla.
    /// </para>
    /// <para>
    /// Zkoušeno i „dojít až na dotyk“ (zkrátit zablokovaný krok jen na délku
    /// k překážce): jednotky se pak namačkaly těsně na sebe a v hrdle úzké
    /// mezery vytvořily stabilní klenbu – dav se zasekl (granulární
    /// zaseknutí). Malé mezery mezi jednotkami nechávají dav proudit.
    /// </para>
    /// <para>
    /// DETERMINISMUS: jen celočíselná aritmetika (porovnání druhých mocnin
    /// v surových jednotkách) a pevné pořadí průchodu mřížkou; při shodě
    /// zanoření vyhrává první nalezená jednotka.
    /// </para>
    /// </remarks>
    internal static class UnitBlocking
    {
        /// <summary>Krok úhlu při hledání volného směru: 30° (1/12 otáčky).</summary>
        private const int ProbeAngle = FixMath.FullTurn / 12;

        /// <summary>Násobky <see cref="ProbeAngle"/>, které se zkoušejí: 30°, 60°, 90°.</summary>
        private static readonly int[] ProbeSteps = { 1, 2, 3 };

        /// <summary>Pořadí stran: nejdřív kladný úhel.</summary>
        private static readonly int[] PositiveFirst = { 1, -1 };

        /// <summary>Pořadí stran: nejdřív záporný úhel.</summary>
        private static readonly int[] NegativeFirst = { -1, 1 };

        /// <summary>
        /// Vrátí pozici, kam se jednotka <paramref name="index"/> smí posunout
        /// z <paramref name="from"/> směrem k <paramref name="to"/>.
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu (mřížka sestavená z <see cref="NavigationRuntime.Positions"/>).</param>
        /// <param name="index">Index jednotky.</param>
        /// <param name="from">Pozice před pohybem.</param>
        /// <param name="to">Požadovaná pozice (už ošetřená kolizí s terénem).</param>
        /// <param name="mode">Které jednotky jsou překážkou a odkud se čtou jejich pozice.</param>
        /// <param name="reach">Jak daleko od <paramref name="from"/> hledat překážky (poloměr + největší poloměr + délka pohybu s rezervou).</param>
        /// <param name="blockers">
        /// Když není null, přidají se sem indexy jednotek, které blokují PŮVODNÍ
        /// požadovanou pozici <paramref name="to"/> (pro žádosti o uhnutí).
        /// </param>
        public static FixVec2 Clip(World world, NavigationRuntime navigation, int index, FixVec2 from, FixVec2 to, BlockingMode mode, Fix reach, List<int>? blockers)
        {
            if (to == from)
            {
                return to;
            }

            if (IsAllowed(world, navigation, index, from, to, mode, reach, blockers, out FixVec2 worstObstacle, out int worstIndex))
            {
                return to;
            }

            // Klouzání po nejvíc zasažené jednotce: odečti složku pohybu,
            // která míří do jejího středu (n = jednotkový vektor od ní k nám).
            FixVec2 normalVector = from - worstObstacle;
            if (normalVector == FixVec2.Zero)
            {
                return from;
            }

            Entity self = world.Entities[index];
            FixVec2 normal = normalVector.Normalized();
            FixVec2 wanted = to - from;
            FixVec2 movement = wanted;
            Fix into = FixVec2.Dot(movement, normal);
            if (into < Fix.Zero)
            {
                movement -= normal * into;
            }

            // Téměř čelní náraz: po odečtení zbyla méně než polovina pohybu.
            // Jednotka by stála (např. řada jednotek, kde přední už dorazila
            // a ostatní do ní míří přesně zezadu – zjištěno ladicím výpisem).
            // Místo toho jde po TEČNĚ kolem překážky – obejde ji. Strana podle
            // znaménka vektorového součinu, při přesné shodě podle dvojice ID.
            if (Separation.RawLengthSquared(movement) * 4 < Separation.RawLengthSquared(wanted))
            {
                FixVec2 tangent = new FixVec2(-normal.Y, normal.X);
                long cross = (normal.X.Raw * wanted.Y.Raw) - (normal.Y.Raw * wanted.X.Raw);
                bool positive = cross > 0 || (cross == 0 && self.Id.Value < world.Entities[worstIndex].Id.Value);
                movement = (positive ? tangent : -tangent) * wanted.Length();
            }

            FixVec2 slid = TerrainCollision.Move(world.Map, world.Obstacles.Tiles, self.MovementIndex, navigation.IsAirLayer(self.MovementIndex), from, from + movement);
            if (slid != from && IsAllowed(world, navigation, index, from, slid, mode, reach, null, out _, out _))
            {
                return slid;
            }

            if (mode != BlockingMode.AllUnitsCurrent)
            {
                return from;
            }

            // Místní vyhýbání („probe directions“): klouzání po jedné překážce
            // nestačí, když je jednotka zaklíněná mezi dvěma (např. na okraji
            // shluku u cíle). Zkusí se směry otočené o ±30°, ±60°, ±90° –
            // nejdřív na stranu, kam ukazovalo klouzání – a vezme se první volný.
            // DETERMINISMUS: pevné pořadí úhlů, otočení přes tabulky FixMath.
            bool preferPositive = (wanted.X.Raw * movement.Y.Raw) - (wanted.Y.Raw * movement.X.Raw) >= 0;
            foreach (int step in ProbeSteps)
            {
                foreach (int sign in preferPositive ? PositiveFirst : NegativeFirst)
                {
                    FixVec2 probe = TerrainCollision.Move(world.Map, world.Obstacles.Tiles, self.MovementIndex, navigation.IsAirLayer(self.MovementIndex), from, from + Rotate(wanted, sign * step * ProbeAngle));
                    if (probe != from && IsAllowed(world, navigation, index, from, probe, mode, reach, null, out _, out _))
                    {
                        return probe;
                    }
                }
            }

            return from;
        }

        /// <summary>Otočí vektor o <paramref name="angle"/> (jednotky <see cref="FixMath.FullTurn"/>).</summary>
        private static FixVec2 Rotate(FixVec2 v, int angle)
        {
            Fix cos = FixMath.Cos(angle);
            Fix sin = FixMath.Sin(angle);
            return new FixVec2((v.X * cos) - (v.Y * sin), (v.X * sin) + (v.Y * cos));
        }

        /// <summary>
        /// True, pokud se jednotka na pozici <paramref name="candidate"/> nezanoří
        /// do žádné překážky víc, než je zanořená na <paramref name="from"/>.
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu.</param>
        /// <param name="index">Index jednotky.</param>
        /// <param name="from">Pozice před pohybem.</param>
        /// <param name="candidate">Zkoumaná nová pozice.</param>
        /// <param name="mode">Které jednotky jsou překážkou.</param>
        /// <param name="reach">Dosah hledání překážek od <paramref name="from"/>.</param>
        /// <param name="blockers">Když není null, přidají se sem všechny blokující jednotky.</param>
        /// <param name="worstObstacle">Pozice překážky s největším zanořením (při false).</param>
        /// <param name="worstIndex">Index té překážky (při false), jinak −1.</param>
        private static bool IsAllowed(World world, NavigationRuntime navigation, int index, FixVec2 from, FixVec2 candidate, BlockingMode mode, Fix reach, List<int>? blockers, out FixVec2 worstObstacle, out int worstIndex)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            Entity self = entities[index];
            bool selfAir = navigation.IsAirLayer(self.MovementIndex);
            worstObstacle = FixVec2.Zero;
            worstIndex = -1;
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
                        if (navigation.IsAirLayer(obstacle.MovementIndex) != selfAir
                            || (mode == BlockingMode.ReturnHome && !obstacle.HasMoveTarget && !navigation.ReturnWaiting[other]))
                        {
                            continue;
                        }

                        FixVec2 obstaclePosition = obstacle.Position;
                        Fix minDistance = self.CollisionRadius + obstacle.CollisionRadius;
                        long minSquared = minDistance.Raw * minDistance.Raw;
                        long candidateSquared = Separation.RawLengthSquared(candidate - obstaclePosition);
                        if (candidateSquared >= minSquared
                            || candidateSquared >= Separation.RawLengthSquared(from - obstaclePosition))
                        {
                            // Mimo překryv, nebo se od překážky vzdaluje – v pořádku.
                            continue;
                        }

                        allowed = false;
                        blockers?.Add(other);
                        long penetration = minSquared - candidateSquared;
                        if (penetration > worstPenetration)
                        {
                            worstPenetration = penetration;
                            worstObstacle = obstaclePosition;
                            worstIndex = other;
                        }
                    }
                }
            }

            return allowed;
        }
    }
}
