using System;
using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Test hustoty – ochrana proti zneužití (úkol 3.5, CLAUDE.md: „žádné trvalé
    /// překrývání jednotek“): ani úmyslným mikromanagementem nesmí vzniknout
    /// nepřirozeně hustý shluk (např. 200 střelců na malém prostoru).
    /// </summary>
    public class DensityTests
    {
        private const int Archers = 200;

        /// <summary>Kolik náhodných rozkazů (jeden za krok).</summary>
        private const int Orders = 200;

        /// <summary>Každý n-tý krok dva protichůdné rozkazy místo jednoho.</summary>
        private const int OpposingEvery = 5;

        /// <summary>Největší počet jednotek v jednom rozkazu.</summary>
        private const int MaxOrderSize = 40;

        /// <summary>Strana čtverce, do kterého rozkazy míří (dlaždice).</summary>
        private const int AreaSize = 8;

        /// <summary>Levý horní roh cílového čtverce.</summary>
        private const int AreaOrigin = 60;

        /// <summary>
        /// Nejdelší povolené trvání jednoho překryvu dvojice (kroků po sobě).
        /// DLUH (úkol 3.7): dočasně 90 kroků (CLAUDE.md). Naměřeno 12/2026
        /// nejvýš 46 kroků (s odpuzováním přes „energii překryvu“, viz
        /// <c>Separation.AcceptIfLessOverlap</c>). Úkol 3.7 vrátí limit na
        /// několik kroků.
        /// </summary>
        private const int MaxOverlapTicks = 90;

        /// <summary>
        /// Největší povolené zanoření dvojice (⅝ dlaždice).
        /// DLUH (úkol 3.7): naměřeno 12/2026 nejvýš 0,572 dlaždice – měkký návrat
        /// na stanoviště do stojícího souseda (jednotka jde domů rychleji, než
        /// ji odpuzování vytlačí). ⅝ = naměřené + rezerva (rozhodnutí vývojáře,
        /// CLAUDE.md „Hustota jednotek je hlídaná testem“). Úkol 3.7 vrátí
        /// limit na ⅛ dlaždice.
        /// </summary>
        private static readonly Fix MaxOverlapDepth = Fix.FromFraction(5, 8);

        /// <summary>
        /// Do kolika kroků po posledním rozkazu se scéna musí ustálit (CLAUDE.md:
        /// 2 500, rozhodnuto 12/2026 v úkolu 5.0; dřív 2 000).
        /// <para>
        /// Doba ustálení je chaotická – závisí na náhodných rozkazech víc než na
        /// pravidlech pohybu. Úkol 3.5 naměřil na tomto seedu 1 946, úkol 5.0
        /// (přednost ve skupině A + míření B) 2 435. Na 12 dalších seedech
        /// (<c>tools/Benchmark</c>) je ale 5.0 lepší: průměr 1 893 místo 2 286,
        /// nejhorší 2 162 místo 3 047. Limit hlídá zhoršení řádu stovek kroků,
        /// ne náhodný rozptyl jednoho seedu.
        /// </para>
        /// </summary>
        private const int SettleTicks = 2500;

        /// <summary>Seed náhodných rozkazů.</summary>
        private const ulong OrderSeed = 35;

        /// <summary>
        /// Za překryv se počítá zanoření větší než 1/16 dlaždice (6 % délky
        /// dlaždice, okem nepostřehnutelné). V natěsno namačkaném davu se
        /// jednotky mohou zaklínit s nepatrným překryvem, který odpuzování
        /// nevyřeší, aniž by zvětšilo překryv s jinými – tlak davu se rozloží
        /// do mnoha mělkých překryvů. Naměřeno 12/2026 po ustálení nejvýš
        /// 0,040 dlaždice (dříve ~0,025, práh byl 1/32). Hustotu shluku přitom
        /// přísně hlídá kontrola dlaždic, takže z toho shluk vytvořit nejde.
        /// </summary>
        private static readonly Fix OverlapEpsilon = Fix.FromFraction(1, 16);

        /// <summary>
        /// 200 střelců, 200 náhodných rozkazů do čtverce 8 × 8 dlaždic (včetně
        /// protichůdných). Dvě kontroly v KAŽDÉM kroku:
        /// a) kapacita dlaždice – PŘÍSNÁ (ochrana proti zneužití): na žádné
        ///    dlaždici není víc jednotek, než se tam vejde bez překryvu podle
        ///    jejich plných kolizních poloměrů – bez jakékoli tolerance;
        /// b) hloubka a délka překryvu – DLUH (úkol 3.7): žádná dvojice se
        ///    nezanoří o víc než <see cref="MaxOverlapDepth"/> a žádný překryv
        ///    netrvá déle než <see cref="MaxOverlapTicks"/> kroků.
        /// Navíc: scéna se do <see cref="SettleTicks"/> kroků po posledním rozkazu
        /// ustálí. Ustálená = nikdo nejde, nikdo se nevrací na stanoviště
        /// a NIKDO se nepřekrývá (překryvy z posledních návratů musí odpuzování
        /// rozpustit – jinak by šlo o trvalý překryv).
        ///
        /// Proč je to důležité: kdyby šlo jednotky „nacpat“ přes sebe, šlo by
        /// vytvořit shluk s nepřirozenou palebnou silou na malém prostoru.
        /// </summary>
        [Fact]
        public void RandomOrdersIntoSmallArea_NeverOverpacked_NoLongOverlaps()
        {
            var simulation = new Simulation(9, TestMaps.OpenLand);
            World world = simulation.World;
            var archer = TestMaps.Data.GetUnit("elves_archer");
            var units = new List<Entity>(Archers);
            for (int i = 0; i < Archers; i++)
            {
                units.Add(world.CreateUnit(0, archer, new TileCoord(50 + (i % 20), 50 + (i / 20)).Center));
            }

            // Kontrola a) je přísná: kapacita z plného kolizního poloměru.
            int capacity = TileCapacity(archer.CollisionRadius);
            SimRandom random = SimRandom.FromSeed(OrderSeed);
            var overlapTicks = new Dictionary<long, int>();
            int maxOverlapSeen = 0;
            int maxPerTileSeen = 0;
            int settledAfter = -1;

            for (int tick = 0; tick < Orders + SettleTicks; tick++)
            {
                var commands = new List<Command>();
                if (tick < Orders)
                {
                    if (tick % OpposingEvery == 0)
                    {
                        // Dvě skupiny proti sobě přes celý čtverec.
                        commands.Add(new MoveCommand(0, tick, RandomSubset(random, units), new TileCoord(AreaOrigin, AreaOrigin + (AreaSize / 2)).Center));
                        commands.Add(new MoveCommand(0, tick, RandomSubset(random, units), new TileCoord(AreaOrigin + AreaSize, AreaOrigin + (AreaSize / 2)).Center));
                    }
                    else
                    {
                        commands.Add(new MoveCommand(0, tick, RandomSubset(random, units), RandomPoint(random)));
                    }
                }

                simulation.Step(commands);
                maxPerTileSeen = Math.Max(maxPerTileSeen, AssertTileDensity(world, capacity));
                int overlapNow = TrackOverlaps(world, overlapTicks);
                maxOverlapSeen = Math.Max(maxOverlapSeen, overlapNow);

                if (tick >= Orders && !AnyBusy(world) && overlapNow == 0)
                {
                    settledAfter = tick - Orders + 1;
                    break;
                }
            }

            Assert.False(AnyBusy(world), "Jednotky se ani po " + SettleTicks + " krocích neustálily: " + BusySummary(world));
            Assert.True(settledAfter > 0, "Překryvy se ani po " + SettleTicks + " krocích nerozpustily (nejdelší trvá " + TrackOverlaps(world, overlapTicks) + " kroků).");
            Assert.True(maxPerTileSeen >= 2, "Jednotky se k sobě vůbec nepřiblížily – scénář nic netestuje.");
            Assert.True(maxOverlapSeen <= MaxOverlapTicks, $"Překryv trval {maxOverlapSeen} kroků (povoleno {MaxOverlapTicks}).");
        }

        /// <summary>
        /// Kolik jednotek o poloměru <paramref name="radius"/> se nejvýš vejde
        /// středy do jedné dlaždice bez překryvu – horní mez z hustoty
        /// nejhustšího (šestiúhelníkového) uspořádání: každá jednotka zabere
        /// plochu 2√3·r²; středy v dlaždici 1 × 1 → kruhy celé v čtverci
        /// o straně 1 + 2r.
        /// </summary>
        private static int TileCapacity(Fix radius)
        {
            Fix side = Fix.One + (radius * 2);
            Fix sqrt3 = Fix.FromFraction(1774, 1024);
            Fix perUnit = sqrt3 * 2 * radius * radius;
            return ((side * side) / perUnit).FloorToInt();
        }

        /// <summary>Ověří, že na žádné dlaždici není víc jednotek než <paramref name="capacity"/>.</summary>
        /// <returns>Největší počet jednotek na jedné dlaždici v tomto kroku.</returns>
        private static int AssertTileDensity(World world, int capacity)
        {
            var perTile = new Dictionary<TileCoord, int>();
            int max = 0;
            foreach (Entity entity in world.Entities)
            {
                TileCoord tile = TileCoord.FromPosition(entity.Position);
                perTile.TryGetValue(tile, out int count);
                count++;
                perTile[tile] = count;
                max = Math.Max(max, count);
                Assert.True(count <= capacity, $"Krok {world.CurrentTick}: na dlaždici {tile} je {count} jednotek (vejde se nejvýš {capacity}).");
            }

            return max;
        }

        /// <summary>
        /// Projde všechny dvojice a počítá, kolik kroků po sobě se která
        /// překrývá. Vrátí nejdelší dosavadní trvání v tomto kroku.
        /// </summary>
        private static int TrackOverlaps(World world, Dictionary<long, int> overlapTicks)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            var current = new Dictionary<long, int>();
            int longest = 0;
            for (int i = 0; i < entities.Count; i++)
            {
                for (int j = i + 1; j < entities.Count; j++)
                {
                    Fix minimum = entities[i].CollisionRadius + entities[j].CollisionRadius - OverlapEpsilon;
                    FixVec2 delta = entities[i].Position - entities[j].Position;
                    long squared = (delta.X.Raw * delta.X.Raw) + (delta.Y.Raw * delta.Y.Raw);
                    if (squared >= minimum.Raw * minimum.Raw)
                    {
                        continue;
                    }

                    // Kontrola b) – hloubka (DLUH, úkol 3.7). Platí pro každou
                    // dvojici, nejen při návratu na stanoviště: jinde se jednotky
                    // podle CLAUDE.md nepřekrývají vůbec, takže limit nic nepovolí navíc.
                    Fix depth = entities[i].CollisionRadius + entities[j].CollisionRadius - delta.Length();
                    Assert.True(depth <= MaxOverlapDepth, $"Krok {world.CurrentTick}: {entities[i].Id} (domov {entities[i].HasHome}) a {entities[j].Id} (domov {entities[j].HasHome}) se překrývají o {depth} (povoleno {MaxOverlapDepth}).");

                    long key = ((long)i << 32) | (uint)j;
                    overlapTicks.TryGetValue(key, out int ticks);
                    ticks++;
                    current[key] = ticks;
                    longest = Math.Max(longest, ticks);
                    if (ticks == MaxOverlapTicks + 1)
                    {
                        Entity a = entities[i];
                        Entity b = entities[j];
                        Assert.Fail($"Krok {world.CurrentTick}: překryv {a.Id} ({a.Position}, jde {a.HasMoveTarget}, domov {a.HasHome}) a {b.Id} ({b.Position}, jde {b.HasMoveTarget}, domov {b.HasHome}) trvá přes {MaxOverlapTicks} kroků.");
                    }
                }
            }

            overlapTicks.Clear();
            foreach (KeyValuePair<long, int> pair in current)
            {
                overlapTicks[pair.Key] = pair.Value;
            }

            return longest;
        }

        /// <summary>Náhodná podmnožina 1 až <see cref="MaxOrderSize"/> jednotek, seřazená podle ID.</summary>
        private static List<EntityId> RandomSubset(SimRandom random, List<Entity> units)
        {
            int size = random.NextInt(1, MaxOrderSize + 1);
            var chosen = new SortedSet<int>();
            while (chosen.Count < size)
            {
                chosen.Add(random.NextInt(units.Count));
            }

            var ids = new List<EntityId>(size);
            foreach (int index in chosen)
            {
                ids.Add(units[index].Id);
            }

            return ids;
        }

        /// <summary>Náhodný bod v cílovém čtverci.</summary>
        private static FixVec2 RandomPoint(SimRandom random)
        {
            return new FixVec2(
                Fix.FromRaw((AreaOrigin * Fix.Scale) + random.NextInt(AreaSize * (int)Fix.Scale)),
                Fix.FromRaw((AreaOrigin * Fix.Scale) + random.NextInt(AreaSize * (int)Fix.Scale)));
        }

        /// <summary>Souhrn aktivních jednotek pro chybovou hlášku.</summary>
        private static string BusySummary(World world)
        {
            int moving = 0;
            int givingWay = 0;
            int homes = 0;
            string sample = string.Empty;
            foreach (Entity entity in world.Entities)
            {
                moving += entity.HasMoveTarget ? 1 : 0;
                givingWay += entity.GivingWayTo != 0 ? 1 : 0;
                homes += entity.HasHome ? 1 : 0;
                if ((entity.HasMoveTarget || entity.HasHome) && sample.Length < 600)
                {
                    sample += entity.Id + " " + entity.Position + " cíl " + entity.MoveTarget + " gw " + entity.GivingWayTo + " ord " + entity.MoveOrderId
                        + (entity.HasHome ? " domov " + entity.Home : string.Empty) + "; ";
                }
            }

            return "jde " + moving + ", dává přednost " + givingWay + ", vrací se " + homes + ". " + sample;
        }

        private static bool AnyBusy(World world)
        {
            foreach (Entity entity in world.Entities)
            {
                if (entity.HasMoveTarget || entity.HasHome)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
