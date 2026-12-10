using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Úkol 5.0 A – přednost v rámci skupiny podle postupu na trase: když se
    /// dvě jdoucí jednotky TÉHOŽ rozkazu vzájemně zablokují, uhne ta, která je
    /// od cíle dál (větší cena cesty); při shodě ta s vyšším EntityId.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Proč.</b> Pravidlo B (<see cref="MovePriority"/>) rozhoduje jen mezi
    /// RŮZNÝMI rozkazy; jednotky téhož rozkazu jsou si „rovné“ a jen se o sebe
    /// ořezávají. V lomeném průchodu („esíčku“) míří dvě sousední jednotky na
    /// střed téže dlaždice, každá ořízne krok té druhé a obě stojí napořád –
    /// vztah „kdo komu uhne“ nebyl antisymetrický (deadlock ze symetrie).
    /// </para>
    /// <para>
    /// <b>Funkce priority</b> (<see cref="Compare"/>): klíč (cena cesty k cíli,
    /// EntityId). Je to ÚPLNÉ uspořádání – pro dvě různé jednotky vždy právě
    /// jedna má přednost. Proto vztah nemůže být symetrický ani cyklický
    /// (A &lt; B &lt; C &lt; A nejde). Stejnou funkci používá i rozbití vzájemného
    /// čekání ve frontě (3.12) – jinak by si zástup a uhýbání mohly odporovat.
    /// </para>
    /// <para>
    /// <b>Cena cesty</b> (<see cref="ProgressCost"/>) je ve stejných jednotkách
    /// pro flow field i A* (<see cref="PathCostTable"/>): u flow fieldu cena
    /// dlaždice v poli, u vlastní cesty součet cen hran po zbytku trasy. Skupina,
    /// kde část jednotek jde po poli a část po záložní A*, se tak porovná správně.
    /// </para>
    /// <para>
    /// <b>Průběh:</b>
    /// 1) Detekce (<see cref="ShouldRequest"/>, volá ji <see cref="YieldPass.Request"/>):
    ///    krok jednotky P ořízl spoluhráč O téhož rozkazu, obě jsou ve fázi
    ///    cesty, obě se aspoň <c>group_yield.detect_ticks</c> kroků nepřiblížily
    ///    k cíli, O chce jít směrem k P (blokování je vzájemné) a P má přednost.
    ///    P požádá O o uhnutí – stejnou cestou jako u pravidla B.
    /// 2) Uhnutí (<see cref="YieldPass"/>): stranou, šikmo vzad, couvnutí po
    ///    ½, ¼ … kroku. O si zapamatuje, komu a od kdy uhýbá
    ///    (<see cref="Entity.YieldingToUnit"/>, <see cref="Entity.YieldingSince"/>).
    /// 3) Držení (<see cref="ComputeHolding"/>): dokud O stojí P v cestě (je
    ///    blízko a před ním ve směru, kam P chce jít) a přednost trvá, O nejde
    ///    k cíli. Jakmile ho P mine nebo O uhne stranou, O pokračuje v cestě.
    /// 4) Řetěz (<see cref="MayPushInChain"/>): uhýbající smí odsunout jen
    ///    spoluhráče, který je od cíle DÁL než on. Klíč podél řetězu jen roste,
    ///    takže řetěz se šíří jen směrem od cíle a cyklus vzniknout nemůže.
    /// </para>
    /// <para>
    /// <b>Proč „vzájemnost“ ze stavu, a ne z minulého kroku.</b> Přesnější by
    /// bylo pamatovat si, kdo komu krok ořízl minule. To by ale byla data mimo
    /// stav – po načtení uložené hry by chyběla a simulace by se rozešla. Proto
    /// se vzájemnost odvodí z toho, kam O chce jít (<see cref="MovementSystem.ApproximateWanted"/>).
    /// </para>
    /// <para>
    /// Netýká se: létajících jednotek (vlastní vrstva kolizí), fáze příchodu
    /// (jednotka s cílovým místem – tam platí 3.9), jednotek, které dávají
    /// přednost podle pravidla B, ani nepřátel (ti se blokují tvrdě, 4.4).
    /// Uhýbající jednotka je JDOUCÍ – stanoviště si nezakládá. Čekání se počítá
    /// jako „čekání kvůli spojencům“ a spadá pod strop 4.9a.
    /// </para>
    /// </remarks>
    internal static class GroupYield
    {
        /// <summary>Cena cesty jednotky, která cestu nezná (nejmenší přednost).</summary>
        public const long UnknownCost = long.MaxValue;

        /// <summary>Je mechanismus zapnutý (<c>group_yield.detect_ticks</c> &gt; 0)?</summary>
        public static bool IsEnabled(World world) => world.Map.Movement.GroupYieldDetectTicks > 0;

        /// <summary>
        /// Porovná přednost dvou jednotek podle postupu na trase.
        /// </summary>
        /// <returns>Záporné číslo, když má přednost <paramref name="a"/> (je blíž cíli), kladné, když <paramref name="b"/>; 0 jen pro tutéž jednotku.</returns>
        /// <remarks>
        /// DETERMINISMUS a antisymetrie: celočíselná cena, pak EntityId – žádné
        /// dvě různé jednotky nejsou „stejné“, takže Compare(a, b) = −Compare(b, a).
        /// </remarks>
        public static int Compare(World world, NavigationRuntime navigation, Entity a, Entity b)
        {
            int byCost = ProgressCost(world, navigation, a).CompareTo(ProgressCost(world, navigation, b));
            return byCost != 0 ? byCost : a.Id.Value.CompareTo(b.Id.Value);
        }

        /// <summary>
        /// Rozbití vzájemného čekání ve frontě (pravidlo 3.12): má jednotka
        /// <paramref name="a"/> přednost před <paramref name="b"/>? Podle
        /// <see cref="Compare"/> (úkol 5.0 sjednotil 3.12 s předností ve skupině);
        /// s vypnutým mechanismem A (<c>detect_ticks</c> = 0) jen podle EntityId
        /// jako před úkolem 5.0 – vypnuté A tak dá přesně původní chování
        /// (měření „před / po“ a test A bez B).
        /// </summary>
        public static bool HasQueuePriority(World world, NavigationRuntime navigation, Entity a, Entity b)
        {
            return IsEnabled(world)
                ? Compare(world, navigation, a, b) < 0
                : a.Id.Value < b.Id.Value;
        }

        /// <summary>
        /// Cena cesty jednotky k cíli (jednotky <see cref="PathCostTable"/>):
        /// u flow fieldu cena její dlaždice v poli, u vlastní cesty součet cen
        /// hran ze současné dlaždice po zbytku trasy; <see cref="UnknownCost"/>,
        /// když cestu nezná.
        /// </summary>
        /// <remarks>VÝKON: u vlastní cesty O(délka zbytku trasy) – volá se jen u zablokovaných dvojic.</remarks>
        public static long ProgressCost(World world, NavigationRuntime navigation, Entity entity)
        {
            TileCoord tile = TileCoord.FromPosition(entity.Position);
            if (entity.MoveMode == MoveMode.FlowField && world.TryGetMoveGroup(entity.MoveGroupId, out MoveGroup? group))
            {
                FlowField field = navigation.GetFlowField(group, world.KnownObstacles(group.Team));
                return field.GetCost(tile);
            }

            if (entity.MoveMode != MoveMode.Path)
            {
                return UnknownCost;
            }

            Map map = world.Map;
            PathCostTable costs = navigation.Pathfinder.Costs;
            int movement = entity.MovementIndex;
            IReadOnlyList<TileCoord> path = entity.Path;
            long total = 0;
            TileCoord previous = tile;
            for (int j = entity.PathIndex; j < path.Count; j++)
            {
                TileCoord next = path[j];
                if (next == previous)
                {
                    continue;
                }

                int dx = next.X - previous.X;
                int dy = next.Y - previous.Y;
                bool adjacent = dx >= -1 && dx <= 1 && dy >= -1 && dy <= 1;
                if (adjacent)
                {
                    int fromCost = costs.GetTileCost(movement, map.GetTerrain(previous.X, previous.Y));
                    int toCost = costs.GetTileCost(movement, map.GetTerrain(next.X, next.Y));
                    total += PathCostTable.EdgeCost(fromCost, toCost, dx != 0 && dy != 0);
                }
                else
                {
                    // Jednotka byla vytlačena z trasy – úsek k ní odhadne
                    // heuristika A* (dolní mez ceny), přesnost tu nehraje roli.
                    total += costs.Heuristic(movement, dx, dy);
                }

                previous = next;
            }

            return total;
        }

        /// <summary>
        /// Smí se na jednotku vztahovat přednost ve skupině? Jdoucí, ve fázi
        /// cesty (bez cílového místa), ne letec, nedává přednost podle pravidla B.
        /// </summary>
        public static bool IsCandidate(NavigationRuntime navigation, Entity entity)
        {
            return entity.HasMoveTarget
                && entity.SlotIndex == Entity.NoSlot
                && entity.GivingWayTo == 0
                && !navigation.IsAirLayer(entity.MovementIndex);
        }

        /// <summary>
        /// Má jednotka <paramref name="requester"/> požádat spoluhráče
        /// <paramref name="blocker"/>, který jí ořízl krok, o uhnutí podle
        /// přednosti ve skupině?
        /// </summary>
        /// <remarks>
        /// Podmínky (viz poznámka u třídy): stejný rozkaz, obě kandidáti
        /// (<see cref="IsCandidate"/>) a žadatel má přednost. Navíc buď
        /// spoluhráč už žadateli uhýbá (pokračování), nebo jde o nové vzájemné
        /// zablokování: obě se <c>detect_ticks</c> kroků nepřiblížily k cíli
        /// a spoluhráč chce jít směrem k žadateli.
        /// </remarks>
        public static bool ShouldRequest(World world, NavigationRuntime navigation, Entity requester, Entity blocker)
        {
            int detectTicks = world.Map.Movement.GroupYieldDetectTicks;
            if (detectTicks <= 0
                || blocker.MoveOrderId != requester.MoveOrderId
                || !IsCandidate(navigation, requester)
                || !IsCandidate(navigation, blocker))
            {
                return false;
            }

            // VÝKON: levné podmínky napřed, cena cesty (u A* úměrná délce trasy) až nakonec.
            bool continuing = blocker.YieldingToUnit == requester.Id.Value;
            if (!continuing && (requester.BlockedTicks < detectTicks || blocker.BlockedTicks < detectTicks))
            {
                return false;
            }

            if (Compare(world, navigation, requester, blocker) >= 0)
            {
                return false;
            }

            return continuing
                || FixVec2.Dot(requester.Position - blocker.Position, MovementSystem.ApproximateWanted(world, navigation, blocker)) > Fix.Zero;
        }

        /// <summary>
        /// Řetěz uhýbání ve skupině: smí uhýbající jednotka <paramref name="self"/>
        /// odsunout spoluhráče <paramref name="blocked"/> téhož rozkazu, který jí
        /// brání couvnout? Jen když je spoluhráč od cíle DÁL (řetěz se šíří jen
        /// směrem od cíle, takže nemůže vzniknout cyklus).
        /// </summary>
        public static bool MayPushInChain(World world, NavigationRuntime navigation, Entity self, Entity blocked)
        {
            return IsEnabled(world)
                && blocked.MoveOrderId == self.MoveOrderId
                && IsCandidate(navigation, self)
                && IsCandidate(navigation, blocked)
                && Compare(world, navigation, self, blocked) < 0;
        }

        /// <summary>
        /// Na začátku kroku: jednotky, které uhýbají spoluhráči s předností
        /// (<see cref="Entity.YieldingToUnit"/>), v tomto kroku DRŽÍ
        /// (<see cref="NavigationRuntime.Holding"/>) – nejdou k cíli. Kdo už
        /// uhýbat nemusí, přestane a pokračuje v cestě.
        /// </summary>
        /// <remarks>
        /// Uhýbání trvá, dokud: obě jednotky mají pořád tentýž rozkaz a jsou ve
        /// fázi cesty, jednotka s předností ji pořád má (<see cref="Compare"/>),
        /// je blízko (součet poloměrů + <see cref="MovementTuning.GiveWayClearance"/>)
        /// a uhýbající je PŘED ní ve směru, kam chce jít – tj. pořád jí stojí v cestě.
        /// Jen „blízko“ nestačí: v dlouhé frontě je jednotka s předností blízko
        /// celé minuty, uhýbající by celou dobu držela a po stropu 4.9a rozkaz
        /// vzdala daleko od cíle (zjištěno měřením davu v esíčku bez míření B).
        /// Volá se po <see cref="MovePriority.ComputeHolding"/>: kdo dává přednost
        /// podle pravidla B, tomu přednost ve skupině končí (pravidlo B má přednost).
        /// DETERMINISMUS: v pořadí EntityId, čte jen stav ze začátku kroku.
        /// </remarks>
        public static void ComputeHolding(World world, NavigationRuntime navigation)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            for (int i = 0; i < entities.Count; i++)
            {
                Entity entity = entities[i];
                if (entity.YieldingToUnit == 0)
                {
                    continue;
                }

                if (!navigation.Holding[i] && StillYielding(world, navigation, entity))
                {
                    navigation.Holding[i] = true;
                }
                else
                {
                    entity.StopYielding();
                }
            }
        }

        /// <summary>Trvá důvod, proč jednotka uhýbá spoluhráči (viz <see cref="ComputeHolding"/>)?</summary>
        private static bool StillYielding(World world, NavigationRuntime navigation, Entity entity)
        {
            if (!IsEnabled(world)
                || !IsCandidate(navigation, entity)
                || !world.TryGetEntity(new EntityId(entity.YieldingToUnit), out Entity? leader)
                || leader.MoveOrderId != entity.MoveOrderId
                || !IsCandidate(navigation, leader))
            {
                return false;
            }

            Fix near = entity.CollisionRadius + leader.CollisionRadius + MovementTuning.GiveWayClearance;
            FixVec2 fromLeader = entity.Position - leader.Position;
            return Separation.RawLengthSquared(fromLeader) < near.Raw * near.Raw
                && FixVec2.Dot(fromLeader, MovementSystem.ApproximateWanted(world, navigation, leader)) > Fix.Zero
                && Compare(world, navigation, leader, entity) < 0;
        }
    }
}
