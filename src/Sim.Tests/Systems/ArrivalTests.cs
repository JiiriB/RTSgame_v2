using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Testy příchodu skupiny (CLAUDE.md „Cílová místa a příchod skupiny“,
    /// pravidla 3.6–3.10) a návratu na stanoviště při příchodu (pravidlo 4.8).
    /// </summary>
    public class ArrivalTests
    {
        private const int GroupSize = 30;

        private const int MaxTicks = 2000;

        private static readonly IReadOnlyList<Command> NoCommands = Array.Empty<Command>();

        private static UnitDef Warrior => TestMaps.Data.GetUnit("elves_warrior");

        private static FixVec2 Target => new TileCoord(90, 64).Center;

        /// <summary>
        /// 3.6 a 3.7 – dvě fáze: během cesty nemá žádná jednotka cílové místo
        /// a míří jen na společný cíl; místo dostane až blízko cíle (v okruhu
        /// příchodu). Proč: s místy už od rozkazu by skupina v úzké chodbě
        /// zabírala všechny pruhy kvůli místům u cíle (viz test chodby š. 2).
        /// </summary>
        [Fact]
        public void DuringTravel_NoSlot_SlotOnlyNearGoal()
        {
            Simulation simulation = StartGroup(out List<Entity> group);
            Fix spacing = group[0].SlotSpacing;

            // Horní mez okruhu příchodu: poloměr shluku VŠECH míst (0,525·s·√n)
            // + rezerva z dat + jedna rozteč (místo smí dostat i jednotka, která
            // se dotkne dorazivšího spoluhráče na okraji řidšího shluku).
            Fix ringBound = (spacing * Fix.FromFraction(525, 1000) * Fix.Sqrt(Fix.FromInt(GroupSize)) * 2)
                + simulation.World.Map.Movement.ArrivalRingExtra + spacing;
            var hadSlot = new HashSet<EntityId>();
            int assignments = 0;
            for (int tick = 0; tick < MaxTicks && AnyMoving(simulation.World); tick++)
            {
                simulation.Step(NoCommands);
                foreach (Entity unit in group)
                {
                    if (!unit.HasMoveTarget)
                    {
                        continue;
                    }

                    if (unit.SlotIndex == Entity.NoSlot)
                    {
                        Assert.Equal(unit.ArrivalCenter, unit.MoveTarget);
                    }
                    else if (hadSlot.Add(unit.Id))
                    {
                        assignments++;
                        Fix distance = FixVec2.Distance(unit.Position, unit.ArrivalCenter);
                        Assert.True(distance <= ringBound, $"Jednotka {unit.Id} dostala místo {distance} dlaždice od cíle (mez {ringBound}).");
                    }
                }
            }

            Assert.False(AnyMoving(simulation.World), "Skupina nedorazila.");
            Assert.True(assignments >= GroupSize / 2, $"Místo dostalo jen {assignments} jednotek – scénář nic netestuje.");
        }

        /// <summary>
        /// 3.8 – plnění od středu: první jednotka, která dostane místo, dostane
        /// středové místo 0 a dorazí přesně do cíle (později ji může proud
        /// příchozích odsunout – to řídí pravidla 3.4/4.8); místa jsou po příchodu různá
        /// (dvě jednotky nikdy nesdílí místo); a jednotky, které přišly zleva,
        /// v první polovině dostávají místa na své (levé) straně – neprocházejí
        /// stojícím davem na odvrácenou stranu.
        /// </summary>
        [Fact]
        public void FirstGetsCenter_SlotsUnique_NearSideFirst()
        {
            Simulation simulation = StartGroup(out List<Entity> group);
            Entity? first = null;
            FixVec2? firstArrivedAt = null;
            int nearSide = 0;
            int firstHalf = 0;
            var seen = new HashSet<EntityId>();
            for (int tick = 0; tick < MaxTicks && AnyMoving(simulation.World); tick++)
            {
                simulation.Step(NoCommands);
                if (first != null && firstArrivedAt == null && !first.HasMoveTarget)
                {
                    firstArrivedAt = first.Position;
                }

                foreach (Entity unit in group)
                {
                    if (unit.HasMoveTarget && unit.SlotIndex != Entity.NoSlot && seen.Add(unit.Id))
                    {
                        first ??= unit;
                        if (seen.Count <= GroupSize / 2)
                        {
                            firstHalf++;
                            nearSide += unit.MoveTarget.X <= Target.X + Fix.FromFraction(1, 2) ? 1 : 0;
                        }
                    }
                }
            }

            Assert.NotNull(first);
            Assert.Equal(0, first!.SlotIndex);
            Assert.Equal(Target, firstArrivedAt);
            // Naměřeno (12/2026) 13 z 15; s výběrem „nejbližší ke středu“ (bez
            // ohledu na stranu) by to byla zhruba polovina.
            Assert.True(nearSide * 10 >= firstHalf * 8, $"Na přivrácené straně jen {nearSide} z {firstHalf} prvních míst.");

            var slots = new HashSet<int>();
            foreach (Entity unit in group)
            {
                if (unit.SlotIndex != Entity.NoSlot)
                {
                    Assert.True(slots.Add(unit.SlotIndex), $"Místo {unit.SlotIndex} mají dvě jednotky.");
                }
            }
        }

        /// <summary>
        /// 4.8 – příchod: stojící spojenec stojí přesně v cíli. Přicházející
        /// jednotka (její cíl je od jeho stanoviště blíž než R) ho odsune a on se
        /// NEVRACÍ – zůstane, kde je, bez stanoviště; přicházející skončí přesně
        /// v cíli. (Průchod – návrat – ověřují testy plné chodby v AllyPassageTests.)
        /// Proč: kdyby se vracel, přetlačoval by se s přicházející o totéž místo.
        /// </summary>
        [Fact]
        public void AllyPushedByArrivingUnit_DoesNotReturn()
        {
            var simulation = new Simulation(7, TestMaps.OpenLand, new[] { 0, 0 });
            Entity ally = simulation.World.CreateUnit(1, Warrior, Target);
            Entity mover = simulation.World.CreateUnit(0, Warrior, new TileCoord(75, 64).Center);
            simulation.Step(new[] { new MoveCommand(0, 0, mover.Id, Target) });

            bool pushed = false;
            for (int tick = 0; tick < MaxTicks && AnyBusy(simulation.World); tick++)
            {
                simulation.Step(NoCommands);
                pushed |= ally.Position != Target;
                Assert.False(ally.HasHome, "Spojenec odsunutý přicházející jednotkou si pamatuje stanoviště.");
            }

            Assert.True(pushed, "Spojenec neuhnul – scénář nic netestuje.");
            Assert.False(AnyBusy(simulation.World), "Pohyb se neustálil.");
            Assert.Equal(Target, mover.Position);
            Assert.NotEqual(Target, ally.Position);
        }

        /// <summary>
        /// DETERMINISMUS a snapshot: skupina se uloží uprostřed příchodu (část
        /// jednotek už má místo, část ještě ne) a načtený svět se dál vyvíjí
        /// stejně – hash v každém kroku shodný. Ověřuje, že parametry míst jsou
        /// ve stavu a rozložení míst se po načtení spočítá stejně.
        /// </summary>
        [Fact]
        public void MidArrival_SurvivesSnapshot()
        {
            Simulation simulation = StartGroup(out List<Entity> group);
            Simulation? loaded = null;
            for (int tick = 0; tick < MaxTicks && AnyMoving(simulation.World); tick++)
            {
                simulation.Step(NoCommands);
                loaded?.Step(NoCommands);
                if (loaded == null && CountWithSlot(group) > 0 && CountWithSlot(group) < GroupSize)
                {
                    loaded = new Simulation(RoundTrip(simulation.World));
                }

                if (loaded != null)
                {
                    Assert.Equal(simulation.World.ComputeHash(), loaded.World.ComputeHash());
                }
            }

            Assert.NotNull(loaded);
        }

        /// <summary>30 bojovníků vlevo (blok 6 × 5) dostane rozkaz do <see cref="Target"/> 60 dlaždic vpravo.</summary>
        private static Simulation StartGroup(out List<Entity> group)
        {
            var simulation = new Simulation(3, TestMaps.OpenLand);
            group = new List<Entity>();
            var ids = new List<EntityId>();
            for (int i = 0; i < GroupSize; i++)
            {
                Entity unit = simulation.World.CreateUnit(0, Warrior, new TileCoord(25 + (i % 6), 62 + (i / 6)).Center);
                group.Add(unit);
                ids.Add(unit.Id);
            }

            simulation.Step(new[] { new MoveCommand(0, 0, ids, Target) });
            foreach (Entity unit in group)
            {
                Assert.Equal(Entity.NoSlot, unit.SlotIndex);
            }

            return simulation;
        }

        private static int CountWithSlot(List<Entity> group)
        {
            int count = 0;
            foreach (Entity unit in group)
            {
                count += unit.HasMoveTarget && unit.SlotIndex != Entity.NoSlot ? 1 : 0;
            }

            return count;
        }

        private static bool AnyMoving(World world)
        {
            foreach (Entity entity in world.Entities)
            {
                if (entity.HasMoveTarget)
                {
                    return true;
                }
            }

            return false;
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

        private static World RoundTrip(World world)
        {
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                world.WriteSnapshot(writer);
            }

            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            return World.ReadSnapshot(reader, world.Map);
        }
    }
}
