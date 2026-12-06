using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Movement;

namespace Rts.Sim.Systems
{
    /// <summary>
    /// Systém viditelnosti a znalosti týmů (úkol 3.6, CLAUDE.md „Mlha války
    /// a znalost týmu“). Po pohybu přepočítá, co který tým vidí, sladí znalost
    /// týmu se skutečností všude, kde ji tým nově vidí, a nechá přeplánovat
    /// cesty, kterých se změna znalosti týká.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Kdy se znalost mění (a jindy nikdy):
    /// 1) dlaždice se pro tým NOVĚ stala viditelnou (jednotka přišla blíž) –
    ///    tým zjistí, co na ní doopravdy je (nový objekt, zmizelý objekt);
    /// 2) změnila se skutečnost (ložisko vzniklo / zmizelo) na dlaždici, kterou
    ///    tým PRÁVĚ vidí – tým to pozná hned (<see cref="OnRealityChanged(World, TileCoord, int, int)"/>);
    ///    vlastní budovu zná tým vlastníka vždy, i bez výhledu.
    /// Změna v mlze se tak týmu „zjeví“ až s případem 1.
    /// </para>
    /// <para>
    /// Objekt přes víc dlaždic tým „vidí“, když vidí aspoň jednu jeho dlaždici
    /// (rozhodnutí úkolu 3.6) – pak zná celý jeho tvar.
    /// </para>
    /// <para>
    /// DETERMINISMUS: týmy se zpracují v pořadí čísla, dlaždice v pořadí
    /// razítkování (podle EntityId). Výsledná znalost je navíc na pořadí
    /// nezávislá – každé sladění jen nastaví „tak, jak to doopravdy je“.
    /// </para>
    /// </remarks>
    public static class VisionSystem
    {
        /// <summary>
        /// Krok systému: volá ho <see cref="Simulation.Step"/> po pohybu.
        /// </summary>
        public static void Step(World world)
        {
            Update(world, null);
        }

        /// <summary>
        /// Skutečnost se změnila na obdélníku (ložisko vzniklo nebo zmizelo).
        /// Nejdřív se dorazítkují jednotky (aby „vidí“ znamenalo vidí teď),
        /// pak týmy, které některou dlaždici obdélníku vidí, změnu poznají.
        /// </summary>
        internal static void OnRealityChanged(World world, TileCoord origin, int width, int height)
        {
            Update(world, new ChangedArea(origin, width, height, NoOwnerTeam));
        }

        /// <summary>
        /// Jako <see cref="OnRealityChanged(World, TileCoord, int, int)"/>, ale
        /// tým <paramref name="ownerTeam"/> změnu pozná i bez výhledu – jde
        /// o jeho vlastní objekt (postavená / zbořená budova, úkol 4.2).
        /// CLAUDE.md: „vlastní a spojenecké objekty zná vždy“.
        /// </summary>
        internal static void OnRealityChanged(World world, TileCoord origin, int width, int height, int ownerTeam)
        {
            Update(world, new ChangedArea(origin, width, height, ownerTeam));
        }

        /// <summary>Hodnota „žádný tým nezná změnu bez výhledu“ (změna ložiska).</summary>
        private const int NoOwnerTeam = -1;

        /// <summary>Společná část: razítkování, sladění znalosti, přeplánování.</summary>
        private static void Update(World world, ChangedArea? change)
        {
            FogOfWar fog = world.Fog;

            // Pole skupin musí být v cache spočítaná podle znalosti PŘED změnou:
            // přeplánování porovnává změněné dlaždice s rozsahem pole. Bez toho
            // by po načtení hry (cache prázdná) pole vzniklo až z nové znalosti
            // a rozhodnutí „přepočítat?“ by mohlo vyjít jinak než v běžící hře.
            KnowledgeReplanner.PrepareFlowFields(world);

            fog.Restamp(world);

            List<int> changed = world.Navigation.ChangedTiles;
            int width = world.Map.Width;
            for (int team = 0; team < FogOfWar.TeamCount; team++)
            {
                changed.Clear();
                foreach (int tile in fog.NewlyVisible(team))
                {
                    SyncTile(world, team, tile, changed);
                }

                if (change is ChangedArea area)
                {
                    for (int y = area.Origin.Y; y < area.Origin.Y + area.Height; y++)
                    {
                        for (int x = area.Origin.X; x < area.Origin.X + area.Width; x++)
                        {
                            int tile = (y * width) + x;
                            if (team == area.OwnerTeam || fog.IsVisible(team, tile))
                            {
                                SyncTile(world, team, tile, changed);
                            }
                        }
                    }
                }

                if (changed.Count > 0)
                {
                    KnowledgeReplanner.Run(world, team, changed);
                }
            }
        }

        /// <summary>
        /// Sladí znalost týmu na jedné (viditelné) dlaždici se skutečností:
        /// zapamatovaný objekt, který tu už není, zapomene; skutečný objekt,
        /// který tu je, si zapamatuje (celý, i s dlaždicemi mimo dohled).
        /// </summary>
        private static void SyncTile(World world, int team, int tile, List<int> changed)
        {
            TeamKnowledge knowledge = world.Fog.GetKnowledge(team);
            int real = world.Obstacles.Tiles[tile];
            int known = knowledge.KnownAt[tile];

            // Objekty se nehýbou a ID se nepoužívají znovu: jiné ID (nebo žádné)
            // na místě zapamatovaného objektu = ten objekt už neexistuje.
            if (known != ObstacleLayer.Empty && known != real)
            {
                knowledge.Forget(new EntityId(known), changed);
            }

            if (real == ObstacleLayer.Empty)
            {
                return;
            }

            if (world.TryGetDeposit(new EntityId(real), out ResourceDeposit? deposit))
            {
                knowledge.See(deposit, changed);
            }
            else if (world.TryGetBuilding(new EntityId(real), out Building? building))
            {
                knowledge.See(building, changed);
            }
        }

        /// <summary>Obdélník, na kterém se změnila skutečnost.</summary>
        private readonly struct ChangedArea
        {
            public ChangedArea(TileCoord origin, int width, int height, int ownerTeam)
            {
                Origin = origin;
                Width = width;
                Height = height;
                OwnerTeam = ownerTeam;
            }

            /// <summary>Tým, který změnu zná i bez výhledu (vlastní objekt), nebo <see cref="NoOwnerTeam"/>.</summary>
            public int OwnerTeam { get; }

            public TileCoord Origin { get; }

            public int Width { get; }

            public int Height { get; }
        }
    }
}
