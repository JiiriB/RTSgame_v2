using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests
{
    /// <summary>
    /// TESTY DETERMINISMU – nejdůležitější testy projektu (CLAUDE.md, sekce 7).
    /// Běží při každém <c>dotnet test</c>, tedy při každém úkolu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Princip deterministického lockstepu: počítače si posílají jen Commandy
    /// a každý si simulaci počítá sám. Funguje to jen tehdy, když stejný
    /// seed + stejné Commandy dají bit po bitu stejný stav. Tyto testy to
    /// ověřují tak, že spustí dvě nezávislé simulace a každý krok porovnají
    /// hash jejich stavu.
    /// </para>
    /// <para>
    /// Omezení: obě simulace běží v jednom procesu na jednom CPU, takže
    /// neodhalí rozdíly MEZI POČÍTAČI (např. float na jiném CPU). Ty hlídají
    /// pravidla ze sekce 1 a <see cref="DeterminismRulesTests"/>. Odhalí ale
    /// všechno ostatní: iteraci slovníku, sdílený stav mezi simulacemi,
    /// závislost na čase, neuložená data, chyby v hashi…
    /// </para>
    /// </remarks>
    public class DeterminismTests
    {
        /// <summary>Počet kroků testu (zadání úkolu 1.3: 2 000 = 200 s hry).</summary>
        private const int TickCount = 2000;

        /// <summary>Seed zápasu.</summary>
        private const ulong MatchSeed = 20261128;

        /// <summary>Seed generátoru příkazů (nezávislý na seedu zápasu).</summary>
        private const ulong CommandSeed = 777;

        /// <summary>
        /// Skupina s flow fieldem musí existovat aspoň v 1/N kroků hlavního testu,
        /// jinak test skupinový pohyb neověřuje (pojistka proti vrácení četnosti).
        /// </summary>
        private const int MinGroupTickShareDivisor = 4;

        /// <summary>
        /// HLAVNÍ TEST: dvě simulace se stejným seedem a stejnými náhodnými
        /// Commandy mají po 2 000 krocích stejný hash – porovnaný v každém
        /// kontrolním kroku (každých <see cref="Simulation.DesyncCheckInterval"/>
        /// kroků, stejně jako kontrola desyncu v multiplayeru).
        ///
        /// Průběžné porovnání (ne jen na konci) má dva důvody: při chybě
        /// víme, ve kterém úseku se simulace rozešly, a nehrozí, že by
        /// se rozdíl náhodou „vyrušil“ a na konci zmizel. Interval místo
        /// každého kroku stačí: rozdíl ve stavu v hashi zůstane i v dalších
        /// krocích (jednotka na jiném místě tam bude i o 9 kroků později).
        ///
        /// Test také ověřuje, že scénář je smysluplný – příkazy byly přijaty
        /// i zamítnuty a stav se opravdu měnil. Jinak by se mohlo stát, že
        /// test „projde“ jen proto, že simulace nic nedělá.
        /// </summary>
        [Fact]
        public void TwoSimulations_SameSeedAndCommands_HaveSameHashEveryTick()
        {
            Simulation a = TestScenario.Create(MatchSeed);
            Simulation b = TestScenario.Create(MatchSeed);
            var generator = new RandomCommandGenerator(CommandSeed);

            ulong initialHash = a.World.ComputeHash();
            Assert.Equal(initialHash, b.World.ComputeHash());

            int accepted = 0;
            int rejected = 0;
            int ticksWithGroups = 0;
            var distinctHashes = new HashSet<ulong>();

            for (int tick = 0; tick < TickCount; tick++)
            {
                // Stejný seznam (tytéž objekty) pro obě simulace – Commandy jsou neměnné.
                List<Command> commands = generator.Generate(tick);
                a.Step(commands);
                b.Step(commands);

                rejected += a.LastRejectedCommandCount;
                accepted += commands.Count - a.LastRejectedCommandCount;
                if (a.World.MoveGroups.Count > 0)
                {
                    ticksWithGroups++;
                }

                // Obě simulace se shodnou, kdy se kontroluje (rozhoduje jen číslo kroku).
                bool checkA = a.TryGetDesyncCheckHash(out ulong hashA);
                bool checkB = b.TryGetDesyncCheckHash(out ulong hashB);
                Assert.Equal(checkA, checkB);
                if (checkA)
                {
                    Assert.True(hashA == hashB, $"Desync v kroku {a.World.CurrentTick}: {hashA:X16} != {hashB:X16}");
                    distinctHashes.Add(hashA);
                }
            }

            Assert.Equal(TickCount, a.World.CurrentTick);
            Assert.Equal(a.World.ComputeHash(), b.World.ComputeHash());
            Assert.True(accepted > 0, "Žádný Command nebyl přijat – scénář nic netestuje.");
            Assert.True(rejected > 0, "Žádný Command nebyl zamítnut – validace se netestuje.");

            // Skupinový pohyb (flow field) se opravdu testuje: skupiny existují
            // v nezanedbatelné části kroků (úkol 3.3 – dřív jen výjimečně).
            Assert.True(
                ticksWithGroups >= TickCount / MinGroupTickShareDivisor,
                $"Skupina s flow fieldem existovala jen v {ticksWithGroups} z {TickCount} kroků.");

            // Každý krok mění aspoň číslo kroku, takže hashe musí být všechny různé.
            Assert.Equal(TickCount / Simulation.DesyncCheckInterval, distinctHashes.Count);
            Assert.DoesNotContain(initialHash, distinctHashes);

            // Jednotky se opravdu pohnuly ze startovních pozic.
            Simulation fresh = TestScenario.Create(MatchSeed);
            int moved = a.World.Entities.Count(e => e.Position != fresh.World.GetEntity(e.Id).Position);
            Assert.True(moved > TestScenario.TotalUnits / 2, $"Pohnulo se jen {moved} jednotek.");
        }

        /// <summary>
        /// Jediný změněný Command uprostřed hry změní výsledný hash.
        ///
        /// Proč je to důležité: kontrola „hashe jsou stejné“ má cenu jen tehdy,
        /// když hash na rozdíl ve stavu opravdu reaguje. Kdyby ComputeHash
        /// vynechal pozice (nebo vracel konstantu), hlavní test by procházel
        /// a desync v multiplayeru by zůstal neodhalen.
        /// </summary>
        [Fact]
        public void SingleDifferentCommand_ChangesHash()
        {
            const int ChangedTick = TickCount / 2;

            Simulation a = TestScenario.Create(MatchSeed);
            Simulation b = TestScenario.Create(MatchSeed);
            var generator = new RandomCommandGenerator(CommandSeed);

            for (int tick = 0; tick < TickCount; tick++)
            {
                List<Command> commands = generator.Generate(tick);
                a.Step(commands);

                if (tick == ChangedTick)
                {
                    // Jednotka č. 1 (hráč 0) dostane v simulaci B navíc příkaz na [100; 100].
                    var extra = new List<Command>(commands)
                    {
                        new MoveCommand(0, tick, new EntityId(1), FixVec2.FromInt(100, 100)),
                    };
                    b.Step(extra);
                }
                else
                {
                    b.Step(commands);
                }
            }

            Assert.NotEqual(a.World.ComputeHash(), b.World.ComputeHash());
        }

        /// <summary>
        /// Jiný seed zápasu = jiný hash (stav generátoru náhody je součástí stavu).
        /// Ověřuje, že se seed do stavu opravdu promítá.
        /// </summary>
        [Fact]
        public void DifferentSeed_ProducesDifferentHash()
        {
            Assert.NotEqual(
                TestScenario.Create(MatchSeed).World.ComputeHash(),
                TestScenario.Create(MatchSeed + 1).World.ComputeHash());
        }

        /// <summary>
        /// Pořadí, v jakém Commandy RŮZNÝCH hráčů dorazí, nesmí ovlivnit výsledek.
        ///
        /// Proč je to důležité: po síti přijdou příkazy na každý počítač
        /// v jiném pořadí (podle pingu). Simulace B dostává každý krok příkazy
        /// hráčů v opačném pořadí (příkazy jednoho hráče si pořadí zachovají –
        /// to už je záměr hráče, např. „jdi sem, pak zastav“).
        /// </summary>
        [Fact]
        public void CommandArrivalOrderBetweenPlayers_DoesNotChangeResult()
        {
            Simulation a = TestScenario.Create(MatchSeed);
            Simulation b = TestScenario.Create(MatchSeed);
            var generator = new RandomCommandGenerator(CommandSeed);

            for (int tick = 0; tick < TickCount; tick++)
            {
                List<Command> commands = generator.Generate(tick);

                // OrderByDescending je stabilní → pořadí v rámci hráče se zachová.
                List<Command> reordered = commands.OrderByDescending(c => c.PlayerId).ToList();

                a.Step(commands);
                b.Step(reordered);
            }

            Assert.Equal(a.World.ComputeHash(), b.World.ComputeHash());
        }

        /// <summary>
        /// Uložení a načtení uprostřed hry: hash po načtení je stejný a načtená
        /// simulace se dál vyvíjí naprosto stejně jako původní.
        ///
        /// Proč je to důležité (CLAUDE.md, sekce 2): každý nový systém musí
        /// projít testem snapshotu. Kdyby se něco ze stavu neuložilo (např.
        /// cíl pohybu nebo stav generátoru náhody), hash hned po načtení by
        /// mohl ještě sedět, ale simulace by se rozešla o pár kroků později –
        /// proto se po načtení ještě 1 000 kroků pokračuje.
        /// </summary>
        [Fact]
        public void SnapshotMidGame_RestoresHashAndContinuesIdentically()
        {
            const int SaveTick = TickCount / 2;

            Simulation original = TestScenario.Create(MatchSeed);
            var generator = new RandomCommandGenerator(CommandSeed);

            for (int tick = 0; tick < SaveTick; tick++)
            {
                original.Step(generator.Generate(tick));
            }

            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                original.World.WriteSnapshot(writer);
            }

            stream.Position = 0;
            World loadedWorld;
            using (var reader = new BinaryReader(stream))
            {
                loadedWorld = World.ReadSnapshot(reader, TestMaps.OpenLand);
            }

            var loaded = new Simulation(loadedWorld);
            Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());

            for (int tick = SaveTick; tick < TickCount; tick++)
            {
                List<Command> commands = generator.Generate(tick);
                original.Step(commands);
                loaded.Step(commands);
                if (original.TryGetDesyncCheckHash(out ulong hashOriginal))
                {
                    Assert.True(loaded.TryGetDesyncCheckHash(out ulong hashLoaded));
                    Assert.Equal(hashOriginal, hashLoaded);
                }
            }

            Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());
        }
    }
}
