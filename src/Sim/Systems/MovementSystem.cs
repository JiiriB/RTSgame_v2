using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Movement;
using Rts.Sim.Systems.Pathfinding;

namespace Rts.Sim.Systems
{
    /// <summary>
    /// Systém pohybu: každý krok posune jednotky po jejich cestě (A*, flow
    /// field nebo přímý let), rozhodne, kdo dorazil, a odsune od sebe
    /// překrývající se jednotky.
    /// </summary>
    /// <remarks>
    /// <para>
    /// „Systém“ ve smyslu entity-component-system: bezstavová logika, která
    /// jednou za krok projde entity a upraví jejich data. Sám si nic nepamatuje –
    /// veškerý stav je ve <see cref="World"/>, takže ho snapshot zachytí celý.
    /// Pomocná pole a mřížka v <see cref="NavigationRuntime"/> jsou jen odvozená data.
    /// </para>
    /// <para>
    /// <b>Pořadí fází v kroku</b> (DETERMINISMUS: pevné):
    /// 1) zachytit pozice a „kdo už dorazil“ a postavit prostorovou mřížku;
    /// 2) řízení (steering): každá jdoucí jednotka v pořadí EntityId zkontroluje
    ///    pravidlo příchodu, určí bod, kam míří, a posune se o svou rychlost –
    ///    ale ne do stojícího nepřítele (<see cref="EnemyBlocking"/>); stojící
    ///    jednotka, která dřív uhnula spojenci, udělá krok zpět na stanoviště
    ///    (<see cref="HomeReturn"/>);
    /// 3) znovu postavit mřížku z nových pozic a provést odpuzování
    ///    (<see cref="Separation"/>);
    /// 4) smazat skupiny pohybu, které už nikdo nepoužívá.
    /// </para>
    /// <para>
    /// <b>Kam jednotka míří.</b> Vždy na další dlaždici cesty – a to z dlaždice,
    /// která je s ní „krokově sousední“ (<see cref="TerrainCollision.CanStep"/>).
    /// Přímka do sousední dlaždice vede jen přes průchozí terén, takže jednotka
    /// nikdy „neřízne“ roh skály. Když ji odpuzování vytlačí jinam, systém
    /// to pozná a cestu opraví (A*), nebo si na flow fieldu přečte nový směr.
    /// </para>
    /// <para>
    /// <b>Pravidlo příchodu</b> (PROVIZORNÍ): do jednoho bodu se 200 jednotek
    /// nevejde – kdyby všechny tlačily na přesný cíl, strkaly by se donekonečna.
    /// Proto jednotka zastaví, když (a) dojde do cíle, nebo (b) se dotkne
    /// spoluhráče ze STEJNÉHO rozkazu, který už dorazil, a zároveň je od cíle
    /// blíž než „poloměr shluku“ (<see cref="ArrivalRadius"/>). Kolem cíle tak
    /// naroste shluk („arrival by contact“). Bez podmínky vzdálenosti by se
    /// zastavil celý zástup za první jednotkou – dav by zamrzl jako dlouhý had.
    /// Alternativa – formace s předem přidělenými místy pro každou jednotku –
    /// je herní rozhodnutí na později.
    /// </para>
    /// </remarks>
    public static class MovementSystem
    {
        /// <summary>Provede jeden krok pohybu všech entit.</summary>
        public static void Step(World world)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            int count = entities.Count;
            if (count == 0)
            {
                world.RemoveUnusedMoveGroups();
                return;
            }

            NavigationRuntime navigation = world.Navigation;
            navigation.EnsureCapacity(count);
            FixVec2[] positions = navigation.Positions;
            int[] arrivedOrders = navigation.ArrivedOrders;

            // 1) Zachycení stavu na začátku kroku. Pravidlo příchodu čte jen tato
            // data, ne pozice už posunuté v tomto kroku – výsledek tak nezávisí
            // na tom, kdo se pohnul dřív.
            Fix maxRadius = Fix.Zero;
            Fix maxSpeed = Fix.Zero;
            Dictionary<int, int> arrivedCounts = navigation.ArrivedCounts;
            arrivedCounts.Clear();
            for (int i = 0; i < count; i++)
            {
                Entity entity = entities[i];
                positions[i] = entity.Position;
                navigation.StepStartPositions[i] = entity.Position;
                maxSpeed = Fix.Max(maxSpeed, entity.MoveSpeed);
                arrivedOrders[i] = entity.HasMoveTarget ? 0 : entity.MoveOrderId;
                maxRadius = Fix.Max(maxRadius, entity.CollisionRadius);

                if (arrivedOrders[i] != 0)
                {
                    arrivedCounts.TryGetValue(arrivedOrders[i], out int arrived);
                    arrivedCounts[arrivedOrders[i]] = arrived + 1;
                }
            }

            navigation.Grid.Build(positions, count);

            // 2) Řízení. DETERMINISMUS: v pořadí EntityId (pořadí seznamu entit).
            // Jednotky se posouvají postupně a ty pozdější vidí už posunuté
            // dřívější – pořadí je ale pevné, takže výsledek je všude stejný.
            for (int i = 0; i < count; i++)
            {
                Entity entity = entities[i];
                if (entity.HasMoveTarget)
                {
                    Steer(world, navigation, i, entity, maxRadius, maxSpeed);
                }
                else if (entity.HasHome)
                {
                    HomeReturn.Step(world, navigation, i, entity, maxSpeed, maxRadius);
                }
            }

            // 3) Odpuzování z nových pozic.
            for (int i = 0; i < count; i++)
            {
                positions[i] = entities[i].Position;
            }

            navigation.Grid.Build(positions, count);
            Separation.Apply(world, navigation, maxRadius);

            // 4) Úklid skupin, jejichž jednotky všechny dorazily.
            world.RemoveUnusedMoveGroups();
        }

        /// <summary>Jeden krok řízení jednotky: příchod, výběr bodu, posun.</summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu.</param>
        /// <param name="index">Index jednotky.</param>
        /// <param name="entity">Jednotka.</param>
        /// <param name="maxRadius">Největší poloměr kolize.</param>
        /// <param name="maxSpeed">Největší rychlost – jak daleko se jiné jednotky mohly od sestavení mřížky posunout.</param>
        private static void Steer(World world, NavigationRuntime navigation, int index, Entity entity, Fix maxRadius, Fix maxSpeed)
        {
            if (TouchesArrivedOrderMate(world.Entities, navigation, index, entity, maxRadius))
            {
                entity.Arrive();
                return;
            }

            Map map = world.Map;
            TileCoord tile = TileCoord.FromPosition(entity.Position);
            if (!TryGetAim(world, navigation, entity, tile, out FixVec2 aim, out bool isFinal))
            {
                // Cesta přestala existovat (nemělo by nastat) – raději zastavit, než bloudit.
                entity.Stop();
                return;
            }

            // Rychlost podle terénu, na kterém jednotka stojí (CLAUDE.md, sekce 4):
            // např. pozemní jednotka v mělké vodě 50 %.
            int percent = map.GetSpeedPercent(entity.MovementIndex, tile.X, tile.Y);
            Fix speed = entity.MoveSpeed * percent / MovementTuning.HundredPercent;

            FixVec2 toAim = aim - entity.Position;
            FixVec2 desired;
            bool reachesAim = Separation.RawLengthSquared(toAim) <= speed.Raw * speed.Raw;
            if (reachesAim)
            {
                // Přichycení (snap): bez něj by jednotka kvůli zaokrouhlení
                // fixed-pointu cíl skoro nikdy netrefila přesně a kmitala kolem něj.
                // Porovnání druhých mocnin je přesné a bez odmocniny.
                desired = aim;
            }
            else
            {
                desired = entity.Position + toAim.Normalized() * speed;
            }

            FixVec2 moved = TerrainCollision.Move(map, entity.MovementIndex, navigation.IsAirLayer(entity.MovementIndex), entity.Position, desired);

            // Stojící nepřátelé blokují průchod (úkol 3.4). Rozkaz zůstává:
            // zablokovaná jednotka tlačí dál a projde, až se cesta uvolní.
            Fix reach = entity.CollisionRadius + maxRadius + speed + maxSpeed;
            moved = EnemyBlocking.Clip(world, navigation, index, entity.Position, moved, useSnapshot: false, reach);
            entity.Position = moved;

            if (isFinal && reachesAim && moved == aim)
            {
                entity.Arrive();
            }
        }

        /// <summary>
        /// Určí bod, ke kterému jednotka v tomto kroku míří.
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu.</param>
        /// <param name="entity">Jdoucí jednotka.</param>
        /// <param name="tile">Dlaždice, na které jednotka stojí.</param>
        /// <param name="aim">Bod, kam jednotka míří.</param>
        /// <param name="isFinal">True, když je to konečný cíl (dosažení = příchod).</param>
        /// <returns>False, když jednotka nemá kudy jít.</returns>
        private static bool TryGetAim(World world, NavigationRuntime navigation, Entity entity, TileCoord tile, out FixVec2 aim, out bool isFinal)
        {
            switch (entity.MoveMode)
            {
                case MoveMode.Direct:
                    aim = entity.MoveTarget;
                    isFinal = true;
                    return true;

                case MoveMode.FlowField:
                    return TryGetFlowFieldAim(world, navigation, entity, tile, out aim, out isFinal);

                default:
                    return TryGetPathAim(world.Map, navigation, entity, tile, out aim, out isFinal);
            }
        }

        /// <summary>
        /// Sledování flow fieldu: na každé dlaždici si jednotka přečte, kterým
        /// směrem je to k cíli, a míří na střed sousední dlaždice v tom směru.
        /// Vytlačená jednotka nic nepřepočítává – na nové dlaždici má prostě nový směr.
        /// </summary>
        private static bool TryGetFlowFieldAim(World world, NavigationRuntime navigation, Entity entity, TileCoord tile, out FixVec2 aim, out bool isFinal)
        {
            if (!world.TryGetMoveGroup(entity.MoveGroupId, out MoveGroup? group))
            {
                // Skupina se maže, až ji nikdo nepoužívá – tohle je chyba v kódu.
                throw new System.InvalidOperationException("Jednotka " + entity.Id + " odkazuje na neexistující skupinu " + entity.MoveGroupId + ".");
            }

            FlowField field = navigation.GetFlowField(group);
            isFinal = false;

            if (tile == field.Goal)
            {
                aim = entity.MoveTarget;
                isFinal = true;
                return true;
            }

            if (field.TryGetNextTile(tile, out TileCoord next))
            {
                // Je-li další dlaždice cílová, míří se rovnou na cílový bod
                // (leží v sousední dlaždici, přímka k němu je bezpečná).
                isFinal = next == field.Goal;
                aim = isFinal ? entity.MoveTarget : next.Center;
                return true;
            }

            // Záložní A*: dlaždice nemá v poli cestu (např. jednotka se sem
            // dostala jinudy). Jednotka přejde na vlastní cestu k cíli skupiny.
            PathResult result = navigation.Pathfinder.FindPath(entity.MovementIndex, tile, field.Goal);
            if (!result.Found)
            {
                aim = entity.Position;
                return false;
            }

            entity.ReplacePath(MoveOrderPlanner.ToArray(result.Waypoints));
            return TryGetPathAim(world.Map, navigation, entity, tile, out aim, out isFinal);
        }

        /// <summary>
        /// Sledování vlastní cesty z A*.
        /// </summary>
        /// <remarks>
        /// Princip:
        /// 1) Stojí-li jednotka na některém z příštích <see cref="MovementTuning.PathLookahead"/>
        ///    bodů cesty, posune ukazatel ZA něj – bod je splněný, jakmile do jeho
        ///    dlaždice vstoupí (nemusí dojít až na střed – zatáčky jsou plynulejší).
        /// 2) Míří na další bod (střed dlaždice), u posledního bodu na přesný cíl.
        /// 3) Není-li současná dlaždice s cílovým bodem krokově sousední (jednotku
        ///    někdo odstrčil), cesta se přepočítá z místa, kde jednotka je.
        ///    Přímka k nesousední dlaždici by mohla vést přes skálu.
        /// </remarks>
        private static bool TryGetPathAim(Map map, NavigationRuntime navigation, Entity entity, TileCoord tile, out FixVec2 aim, out bool isFinal)
        {
            IReadOnlyList<TileCoord> path = entity.Path;
            int index = entity.PathIndex;
            int lookaheadEnd = System.Math.Min(path.Count, index + MovementTuning.PathLookahead);
            for (int j = index; j < lookaheadEnd; j++)
            {
                if (path[j] == tile)
                {
                    index = j + 1;
                    break;
                }
            }

            entity.SetPathIndex(index);
            TileCoord goalTile = path[path.Count - 1];
            TileCoord aimTile = index < path.Count ? path[index] : goalTile;

            if (aimTile != tile && !TerrainCollision.CanStep(map, entity.MovementIndex, tile, aimTile))
            {
                // Vytlačení z cesty → nová cesta ze současné dlaždice. Jednotka
                // je pořád ve stejné oblasti dosažitelnosti (kolize s terénem ji
                // nepustí přes roh ani do skály), takže cesta k cíli existuje.
                PathResult result = navigation.Pathfinder.FindPath(entity.MovementIndex, tile, goalTile);
                if (!result.Found)
                {
                    aim = entity.Position;
                    isFinal = false;
                    return false;
                }

                entity.ReplacePath(MoveOrderPlanner.ToArray(result.Waypoints));
                path = entity.Path;
                aimTile = entity.PathIndex < path.Count ? path[entity.PathIndex] : goalTile;
            }

            isFinal = aimTile == goalTile;
            aim = isFinal ? entity.MoveTarget : aimTile.Center;
            return true;
        }

        /// <summary>
        /// Poloměr shluku pro pravidlo příchodu: jak daleko od cíle smí
        /// jednotka zastavit o dorazivšího spoluhráče, když už jich dorazilo
        /// <paramref name="arrivedCount"/>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Odvození: k kruhů o průměru d zabere při nejhustším uspořádání
        /// (šestiúhelníkovém, hustota ~0,9) kruh o poloměru ≈ 0,53 · d · √k.
        /// Bereme <see cref="MovementTuning.ArrivalSpreadPercent"/> % z d · √(k + 1),
        /// kde d = r + r_max (průměr dvojice jednotek).
        /// </para>
        /// <para>
        /// Poloměr roste s každou dorazivší jednotkou. Když je shluk „plný“
        /// (cíl v rohu, u zdi), přicházející jednotky ho mírně stlačí – odpuzování
        /// je měkké (řeší jen část překryvu za krok) – a pak se do něj vejdou.
        /// Proto i poslední jednotka zástupu vždy zastaví a nikdo netlačí donekonečna.
        /// </para>
        /// </remarks>
        internal static Fix ArrivalRadius(Fix radius, Fix maxRadius, int arrivedCount)
        {
            Fix spread = (radius + maxRadius) * Fix.Sqrt(Fix.FromInt(arrivedCount + 1));
            return spread * MovementTuning.ArrivalSpreadPercent / MovementTuning.HundredPercent + MovementTuning.ArrivalContactSlack;
        }

        /// <summary>
        /// Pravidlo příchodu (b): dotýká se jednotka spoluhráče ze stejného
        /// rozkazu, který už dorazil, a je dost blízko cíle? Čte jen pozice
        /// a stav ze začátku kroku.
        /// </summary>
        private static bool TouchesArrivedOrderMate(IReadOnlyList<Entity> entities, NavigationRuntime navigation, int index, Entity entity, Fix maxRadius)
        {
            int order = entity.MoveOrderId;
            if (order == 0 || !navigation.ArrivedCounts.TryGetValue(order, out int arrivedCount))
            {
                return false;
            }

            FixVec2[] positions = navigation.Positions;
            Fix arrivalRadius = ArrivalRadius(entity.CollisionRadius, maxRadius, arrivedCount);
            if (Separation.RawLengthSquared(positions[index] - entity.MoveTarget) > arrivalRadius.Raw * arrivalRadius.Raw)
            {
                return false;
            }

            int[] arrivedOrders = navigation.ArrivedOrders;
            bool selfAir = navigation.IsAirLayer(entity.MovementIndex);
            Fix slack = MovementTuning.ArrivalContactSlack;
            FixVec2 position = positions[index];

            navigation.Grid.GetCellRange(position, entity.CollisionRadius + maxRadius + slack, out int minX, out int minY, out int maxX, out int maxY);
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    foreach (int other in navigation.Grid.GetCell(cx, cy))
                    {
                        if (other == index || arrivedOrders[other] != order)
                        {
                            continue;
                        }

                        Entity mate = entities[other];
                        if (navigation.IsAirLayer(mate.MovementIndex) != selfAir)
                        {
                            continue;
                        }

                        Fix contact = entity.CollisionRadius + mate.CollisionRadius + slack;
                        if (Separation.RawLengthSquared(position - positions[other]) <= contact.Raw * contact.Raw)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }
    }
}
