using System;
using System.Collections.Generic;
using Rts.Game.Logic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Xunit;

namespace Rts.Game.Tests
{
    /// <summary>
    /// Testy lokálního stavu ovládání (úkol 6.2): výběr, skupiny, výběr myší a fronta
    /// příkazů se zpožděním. Nic z toho není ve stavu simulace – proto stačí čistá logika.
    /// </summary>
    public class SelectionTests
    {
        private static readonly EntityId A = new EntityId(1);
        private static readonly EntityId B = new EntityId(2);
        private static readonly EntityId C = new EntityId(3);

        /// <summary>Klik vybere, Shift + klik přidá a podruhé odebere; prázdný výběr = None.</summary>
        [Fact]
        public void Toggle_AddsAndRemoves()
        {
            var selection = new Selection();
            selection.SetUnits(new[] { A });
            selection.ToggleUnit(B);
            Assert.Equal(new[] { A, B }, selection.Units);

            selection.ToggleUnit(A);
            selection.ToggleUnit(B);
            Assert.True(selection.IsEmpty);
        }

        /// <summary>
        /// Druhy výběru se nemíchají: vybraná budova se přidáním jednotek nahradí
        /// a výběr budovy jednotky zruší (rozkazy jdou buď jednotkám, nebo budově).
        /// </summary>
        [Fact]
        public void Kinds_DoNotMix()
        {
            var selection = new Selection();
            selection.SetSingle(C, SelectionKind.OwnBuilding);
            selection.AddUnits(new[] { A, B });
            Assert.Equal(SelectionKind.OwnUnits, selection.Kind);
            Assert.False(selection.Contains(C));

            selection.SetSingle(C, SelectionKind.Foreign);
            Assert.Empty(selection.Units);
            Assert.True(selection.Contains(C));
        }

        /// <summary>Přidání obdélníkem nezdvojí jednotky, které už vybrané jsou.</summary>
        [Fact]
        public void AddUnits_NoDuplicates()
        {
            var selection = new Selection();
            selection.SetUnits(new[] { A, B });
            selection.AddUnits(new[] { B, C });
            Assert.Equal(new[] { A, B, C }, selection.Units);
        }

        /// <summary>Mrtvé a nevidané objekty z výběru zmizí; když nezbude nic, výběr je prázdný.</summary>
        [Fact]
        public void Prune_DropsDeadAndHidden()
        {
            var selection = new Selection();
            selection.SetUnits(new[] { A, B });
            selection.Prune(id => id != A);
            Assert.Equal(new[] { B }, selection.Units);

            selection.SetSingle(C, SelectionKind.Foreign);
            selection.Prune(_ => false);
            Assert.True(selection.IsEmpty);
        }

        /// <summary>
        /// Skupiny: Ctrl + číslo uloží, číslo vybere (mrtvé vyřadí), dvojí stisk do 0,4 s
        /// = přesun kamery; třetí stisk hned potom dvojí stisk znovu nehlásí.
        /// </summary>
        [Fact]
        public void ControlGroups_RecallAndDoublePress()
        {
            var groups = new ControlGroups();
            groups.Assign(3, new[] { A, B, C });

            IReadOnlyList<EntityId> units = groups.Recall(3, 10.0, id => id != B, out bool first);
            Assert.Equal(new[] { A, C }, units);
            Assert.False(first);

            groups.Recall(3, 10.3, _ => true, out bool second);
            Assert.True(second);

            groups.Recall(3, 10.5, _ => true, out bool third);
            Assert.False(third);

            groups.Recall(3, 12.0, _ => true, out bool late);
            Assert.False(late);
            Assert.Throws<ArgumentOutOfRangeException>(() => groups.Assign(0, new[] { A }));
        }

        /// <summary>Stisk jiného čísla mezi dvěma stisky dvojí stisk ruší.</summary>
        [Fact]
        public void ControlGroups_OtherGroupBreaksDoublePress()
        {
            var groups = new ControlGroups();
            groups.Assign(1, new[] { A });
            groups.Assign(2, new[] { B });
            groups.Recall(1, 0.0, _ => true, out _);
            groups.Recall(2, 0.1, _ => true, out _);
            groups.Recall(1, 0.2, _ => true, out bool doublePress);
            Assert.False(doublePress);
        }

        /// <summary>
        /// Klik vybere jednotku, jejíž kruh bod obsahuje; při překryvu tu, jejíž střed
        /// je blíž, při shodě bližší ke kameře. Klik vedle = nic.
        /// </summary>
        [Fact]
        public void PickUnit_NearestCenterThenDepth()
        {
            var units = new List<ScreenUnit>
            {
                new ScreenUnit(A, 0, "x", 100, 100, 10, 20),
                new ScreenUnit(B, 0, "x", 108, 100, 10, 10),
                new ScreenUnit(C, 0, "x", 300, 300, 10, 5),
            };
            Assert.Equal(A, ObjectPicker.PickUnit(units, 101, 100));
            Assert.Equal(B, ObjectPicker.PickUnit(units, 104, 100)); // stejně daleko → bližší ke kameře
            Assert.False(ObjectPicker.PickUnit(units, 200, 200).IsValid);
        }

        /// <summary>Obdélník bere jen vlastní jednotky a jde táhnout libovolným směrem.</summary>
        [Fact]
        public void Rectangle_OwnUnitsAnyDirection()
        {
            var units = new List<ScreenUnit>
            {
                new ScreenUnit(A, 0, "x", 50, 50, 5, 1),
                new ScreenUnit(B, 1, "x", 60, 60, 5, 1),
                new ScreenUnit(C, 0, "x", 500, 500, 5, 1),
            };
            Assert.Equal(new[] { A }, ObjectPicker.UnitsInRectangle(units, 0, 100, 100, 0, 0));
        }

        /// <summary>Dvojklik: vlastní jednotky stejného typu (cizí stejného typu ne).</summary>
        [Fact]
        public void SameType_OwnOnly()
        {
            var archer = new ScreenUnit(A, 0, "elves_archer", 0, 0, 5, 1);
            var units = new List<ScreenUnit>
            {
                archer,
                new ScreenUnit(B, 0, "elves_warrior", 0, 0, 5, 1),
                new ScreenUnit(C, 0, "elves_archer", 0, 0, 5, 1),
                new ScreenUnit(new EntityId(4), 1, "elves_archer", 0, 0, 5, 1),
            };
            Assert.Equal(new[] { A, C }, ObjectPicker.SameType(units, archer));
        }

        /// <summary>
        /// Fronta příkazů: příkaz se vydá jen pro svůj krok, a příkaz, na který se zapomnělo
        /// (starší krok), je chyba – v lockstepu by se tiše ztratil.
        /// </summary>
        [Fact]
        public void Scheduler_ReleasesOnlyOnItsTick()
        {
            var scheduler = new CommandScheduler(new CommandSettings { DelayTicks = CommandSettings.MultiplayerDelayTicks });
            int tick = scheduler.NextTick(10);
            Assert.Equal(12, tick);
            scheduler.Schedule(new StopCommand(0, tick, A));

            Assert.Empty(scheduler.TakeFor(10));
            Assert.Empty(scheduler.TakeFor(11));
            Assert.Single(scheduler.TakeFor(12));
            Assert.Equal(0, scheduler.PendingCount);

            scheduler.Schedule(new StopCommand(0, 13, A));
            Assert.Throws<InvalidOperationException>(() => scheduler.TakeFor(14));
            Assert.Throws<ArgumentException>(() => new CommandScheduler(new CommandSettings { DelayTicks = 0 }));
        }
    }
}
