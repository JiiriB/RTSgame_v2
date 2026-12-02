using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Přednost v pohybu mezi spojenci (pravidlo B, CLAUDE.md sekce Pohyb):
    /// kdo komu uhýbá.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Každá jednotka má „účinné číslo rozkazu“ – MENŠÍ číslo = větší přednost:
    /// <list type="bullet">
    /// <item>jdoucí jednotka: číslo svého rozkazu (<see cref="Entity.MoveOrderId"/>) –
    /// dřívější rozkaz má přednost;</item>
    /// <item>jdoucí jednotka, která dává přednost (<see cref="Entity.GivingWayTo"/>):
    /// číslo rozkazu, kterému ustupuje – jedná „za něj“, takže smí z cesty
    /// odsunout i spoluhráče ze své skupiny (couvání celé skupiny řetězem);</item>
    /// <item>stojící jednotka: nejmenší přednost (<see cref="Standing"/>) –
    /// uhne každému jdoucímu spojenci (úkol 3.4).</item>
    /// </list>
    /// Stejné číslo (např. jednotky jednoho rozkazu) = nikdo nemá přednost,
    /// jednotky se jen ořezávají o sebe a čekají ve frontě.
    /// Mezi nepřáteli přednost neplatí – blokují se tvrdě.
    /// </para>
    /// <para>
    /// DETERMINISMUS: čísla rozkazů se přidělují v pořadí zpracování Commandů
    /// (seřazených podle hráče), takže i rozkazy ze stejného kroku mají na všech
    /// počítačích stejné pořadí.
    /// </para>
    /// </remarks>
    internal static class MovePriority
    {
        /// <summary>Účinné číslo stojící jednotky – nejmenší přednost.</summary>
        public const int Standing = int.MaxValue;

        /// <summary>
        /// VLASTNÍ číslo rozkazu jednotky (bez ohledu na dávání přednosti):
        /// číslo rozkazu jdoucí jednotky, <see cref="Standing"/> u stojící.
        /// </summary>
        /// <remarks>
        /// Podle něj se rozhoduje, KOHO smí jednotka s předností p požádat
        /// o uhnutí nebo odsunout: každého s vlastním číslem &gt; p. Kdyby se
        /// použilo účinné číslo, jednotka, která už dává přednost rozkazu p,
        /// by byla s jednotkami p „rovnocenná“ – nešlo by ji znovu požádat
        /// a řetěz couvání by ji přeskočil; obě skupiny v úzké chodbě
        /// zamrzly (zjištěno ladicím výpisem).
        /// </remarks>
        public static int OwnOrder(Entity entity) => entity.HasMoveTarget ? entity.MoveOrderId : Standing;

        /// <summary>Účinné číslo rozkazu jednotky (menší = větší přednost).</summary>
        public static int EffectiveOrder(Entity entity)
        {
            if (!entity.HasMoveTarget)
            {
                return Standing;
            }

            return entity.GivingWayTo != 0 ? entity.GivingWayTo : entity.MoveOrderId;
        }

        /// <summary>
        /// Pro každou jdoucí jednotku určí, zda v tomto kroku DRŽÍ přednost
        /// dřívějšímu rozkazu (<see cref="NavigationRuntime.Holding"/>) – stojí
        /// a k cíli nejde; uhne jen na žádost. Volá se na začátku kroku.
        /// </summary>
        /// <remarks>
        /// <para>
        /// 1) Semínka: jednotky, které dávají přednost (<see cref="Entity.GivingWayTo"/>)
        ///    a jednotka toho rozkazu je pořád blízko (<see cref="IsOrderNear"/>).
        /// 2) Uzávěr po dotecích (průchod do šířky): drží i jdoucí jednotka
        ///    STEJNÉHO rozkazu jako držící, která se jí dotýká – a převezme číslo
        ///    rozkazu, kterému se ustupuje. Celá skupina s pozdějším rozkazem tak
        ///    v chodbě stojí jako celek a řetěz couvání ji posouvá.
        /// 3) Kdo dával přednost, ale nedrží (dřívější rozkaz už prošel), přestane
        ///    a pokračuje ke svému cíli.
        /// </para>
        /// <para>
        /// Proč uzávěr: bez něj zadní jednotky ustupující skupiny (daleko od
        /// skupiny s předností) přestaly dávat přednost a znovu vykročily
        /// dopředu – proti vlastním couvajícím spoluhráčům. Couvání se tak
        /// v každém kroku zrušilo a skupiny 20 proti 20 v chodbě široké
        /// 2 dlaždice zamrzly napořád (zjištěno měřením, tools/Benchmark arrival).
        /// </para>
        /// <para>
        /// DETERMINISMUS: semínka v pořadí EntityId, šíření z fronty v pořadí
        /// přidání, sousedé v pevném pořadí mřížky. Výsledná množina je uzávěr –
        /// nezávisí na pořadí; číslo převzatého rozkazu se bere jako minimum.
        /// </para>
        /// </remarks>
        public static void ComputeHolding(World world, NavigationRuntime navigation, Fix maxRadius, Fix reachMargin)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            List<int> queue = navigation.WaitingQueue;
            queue.Clear();
            for (int i = 0; i < entities.Count; i++)
            {
                Entity entity = entities[i];
                bool seed = entity.HasMoveTarget && entity.GivingWayTo != 0
                    && IsOrderNear(world, navigation, i, entity, entity.GivingWayTo, maxRadius, reachMargin);
                navigation.Holding[i] = seed;
                if (seed)
                {
                    queue.Add(i);
                }
            }

            Fix slack = MovementTuning.ArrivalContactSlack;
            for (int q = 0; q < queue.Count; q++)
            {
                Entity holder = entities[queue[q]];
                bool selfAir = navigation.IsAirLayer(holder.MovementIndex);
                navigation.Grid.GetCellRange(holder.Position, holder.CollisionRadius + maxRadius + slack, out int minX, out int minY, out int maxX, out int maxY);
                for (int cy = minY; cy <= maxY; cy++)
                {
                    for (int cx = minX; cx <= maxX; cx++)
                    {
                        foreach (int other in navigation.Grid.GetCell(cx, cy))
                        {
                            Entity mate = entities[other];
                            if (navigation.Holding[other] || !mate.HasMoveTarget || mate.MoveOrderId != holder.MoveOrderId
                                || navigation.IsAirLayer(mate.MovementIndex) != selfAir)
                            {
                                continue;
                            }

                            Fix contact = holder.CollisionRadius + mate.CollisionRadius + slack;
                            if (Separation.RawLengthSquared(holder.Position - mate.Position) <= contact.Raw * contact.Raw)
                            {
                                mate.GiveWayTo(holder.GivingWayTo);
                                navigation.Holding[other] = true;
                                queue.Add(other);
                            }
                        }
                    }
                }
            }

            for (int i = 0; i < entities.Count; i++)
            {
                if (!navigation.Holding[i] && entities[i].GivingWayTo != 0)
                {
                    entities[i].StopGivingWay();
                }
            }
        }

        /// <summary>
        /// Je blízko jednotky (součet poloměrů + <see cref="MovementTuning.GiveWayClearance"/>)
        /// spojenecká jdoucí jednotka rozkazu <paramref name="order"/>?
        /// </summary>
        /// <remarks>
        /// Počítají se jen SKUTEČNÉ jednotky toho rozkazu, ne jednotky, které mu
        /// samy dávají přednost – jinak by se dvě couvající jednotky téže skupiny
        /// navzájem držely v čekání navždy.
        /// </remarks>
        private static bool IsOrderNear(World world, NavigationRuntime navigation, int index, Entity entity, int order, Fix maxRadius, Fix reachMargin)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            bool selfAir = navigation.IsAirLayer(entity.MovementIndex);
            Fix clearance = MovementTuning.GiveWayClearance;
            navigation.Grid.GetCellRange(entity.Position, entity.CollisionRadius + maxRadius + clearance + reachMargin, out int minX, out int minY, out int maxX, out int maxY);
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    foreach (int other in navigation.Grid.GetCell(cx, cy))
                    {
                        Entity unit = entities[other];
                        if (other == index || !unit.HasMoveTarget || unit.MoveOrderId != order
                            || navigation.IsAirLayer(unit.MovementIndex) != selfAir
                            || !world.AreAllies(entity.OwnerId, unit.OwnerId))
                        {
                            continue;
                        }

                        Fix distance = entity.CollisionRadius + unit.CollisionRadius + clearance;
                        if (Separation.RawLengthSquared(entity.Position - unit.Position) < distance.Raw * distance.Raw)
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
