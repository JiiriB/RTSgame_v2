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

        /// <summary>Nejdelší povolené trvání jednoho překryvu (kroků po sobě).</summary>
        private const int MaxOverlapTicks = 10;

        /// <summary>
        /// Největší povolené zanoření při návratu na stanoviště (3/16 dlaždice) –
        /// CLAUDE.md: „povolený je jen krátký a malý přechodný překryv (např. při
        /// návratu na stanoviště v namačkaném davu)“. Naměřeno (12/2026) nejvýš
        /// ~0,16 dlaždice; 3/16 ≈ 0,19 = naměřená hodnota + rezerva (rozhodnutí
        /// vývojáře). I takový překryv musí skončit do <see cref="MaxOverlapTicks"/> kroků.
        /// </summary>
        private static readonly Fix ReturnOverlapMax = Fix.FromFraction(3, 16);

        /// <summary>Kroky na doběhnutí po posledním rozkazu.</summary>
        private const int SettleTicks = 1500;

        /// <summary>Seed náhodných rozkazů.</summary>
        private const ulong OrderSeed = 35;

        /// <summary>
        /// Za překryv se počítá zanoření větší než 1/32 dlaždice (3 % délky
        /// dlaždice, okem nepostřehnutelné). V hustém hloučku se dvě jednotky
        /// mohou zaklínit s nepatrným překryvem, který odpuzování nevyřeší, aniž
        /// by zvětšilo překryv s jinými (naměřeno ~0,025 dlaždice). Hustotu
        /// shluku přitom hlídá kontrola dlaždic, takže z toho shluk vytvořit nejde.
        /// </summary>
        private static readonly Fix OverlapEpsilon = Fix.FromFraction(1, 32);

        /// <summary>
        /// Tolerance hustoty: krátký přechodný překryv do 1/8 dlaždice (návrat
        /// na stanoviště, odpuzování) – poloměr pro výpočet kapacity dlaždice
        /// se o polovinu zmenší.
        /// </summary>
        private static readonly Fix DensityTolerance = Fix.FromFraction(1, 8);

        /// <summary>
        /// 200 střelců, 200 náhodných rozkazů do čtverce 8 × 8 dlaždic (včetně
        /// protichůdných). V ŽÁDNÉM kroku:
        /// 1) není na žádné dlaždici víc jednotek, než se tam vejde bez překryvu
        ///    (s tolerancí na krátký malý překryv);
        /// 2) netrvá žádný překryv dvojice déle než <see cref="MaxOverlapTicks"/> kroků
        ///    (ani při návratu na stanoviště) a překryv jednotky, která se vrací
        ///    na stanoviště, je malý (nejvýš <see cref="ReturnOverlapMax"/>);
        /// 3) na konci se vše ustálí a NIKDO se nepřekrývá.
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

            int capacity = TileCapacity(archer.CollisionRadius - (DensityTolerance / 2));
            SimRandom random = SimRandom.FromSeed(OrderSeed);
            var overlapTicks = new Dictionary<long, int>();
            int maxOverlapSeen = 0;
            int maxPerTileSeen = 0;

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
                maxOverlapSeen = Math.Max(maxOverlapSeen, TrackOverlaps(world, overlapTicks));

                if (tick >= Orders && !AnyBusy(world))
                {
                    break;
                }
            }

            Assert.False(AnyBusy(world), "Jednotky se ani po " + SettleTicks + " krocích neustálily: " + BusySummary(world));
            Assert.Equal(0, TrackOverlaps(world, new Dictionary<long, int>()));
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

                    if (entities[i].HasHome || entities[j].HasHome)
                    {
                        // Návrat na stanoviště: povolený malý přechodný překryv
                        // (hloubka), ale stejně krátký jako ostatní (trvání níže).
                        Fix depth = entities[i].CollisionRadius + entities[j].CollisionRadius - delta.Length();
                        Assert.True(depth <= ReturnOverlapMax, $"Krok {world.CurrentTick}: při návratu se {entities[i].Id} a {entities[j].Id} překrývají o {depth}.");
                    }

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
