using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Útok za pohybu (úkol 5.3, <see cref="AttackMoveCommand"/>): skupina cestou porazí
    /// nepřátele a dojde do cíle, zablokovaná skupina zaútočí na blokující nepřátele
    /// (a <see cref="MoveCommand"/> ve stejné situaci ne), bojovník zblízka ignoruje
    /// letce, limit pronásledování od místa zpozorování, priorita útočníků při výběru
    /// cíle, determinismus a uložení uprostřed boje.
    /// </summary>
    public class AttackMoveTests
    {
        /// <summary>Hráč 0 (elfové) a hráč 1 (nemrtví) jsou nepřátelé.</summary>
        private const int Me = 0;

        private const int Foe = 1;

        /// <summary>Řada cíle všech scén (střed mapy 128 × 128).</summary>
        private const int RouteY = 60;

        /// <summary>Zeď chodby: sloupce 50–52 jsou skála kromě řad 60 a 61 (chodba široká 2).</summary>
        private const int WallStart = 50;

        private const int WallEnd = 52;

        /// <summary>Limit pronásledování útoku za pohybu v datech (PROVIZORNÍ 8 dlaždic).</summary>
        private const int ChaseLimit = 8;

        /// <summary>Jak blízko cíle musí přeživší skončit, aby „došli do cíle“ (shluk kolem bodu).</summary>
        private static readonly Fix ArrivalTolerance = Fix.FromInt(6);

        /// <summary>
        /// HLAVNÍ TEST: skupina elfů (8 bojovníků, 4 střelci) dostane útok za pohybu přes
        /// místo, kde stojí oddíl nemrtvých. Cestou se s nimi utká, všechny porazí a pak
        /// dojde do cíle; tam útok za pohybu skončí (z jednotek jsou obyčejné stojící).
        /// Proč: to je celý smysl příkazu – „prober se k cíli“.
        /// </summary>
        [Fact]
        public void Group_DefeatsEnemiesOnTheWay_AndReachesGoal()
        {
            Simulation simulation = CreateField(1, out List<Entity> mine, out List<Entity> foes);
            World world = simulation.World;

            simulation.AttackMove(Me, 100, RouteY, mine.ToArray());
            FixVec2 goal = new TileCoord(100, RouteY).Center;
            simulation.RunUntil(
                () => foes.All(f => !world.IsAlive(f)) && Alive(world, mine).All(u => !u.HasMoveTarget && !u.Combatant!.HasTarget),
                3000,
                "nepřátelé padnou a skupina dojde do cíle");

            List<Entity> survivors = Alive(world, mine);
            Assert.True(survivors.Count >= mine.Count / 2, "Elfové prohráli – scéna je špatně postavená.");
            foreach (Entity unit in survivors)
            {
                Assert.True(FixVec2.Distance(unit.Position, goal) <= ArrivalTolerance, "Jednotka " + unit.Id + " nedošla do cíle.");
                Assert.False(unit.Combatant!.HasAttackMove, "Útok za pohybu po příchodu neskončil.");
            }
        }

        /// <summary>
        /// Zablokovaná skupina zaútočí na blokující nepřátele: chodbu širokou 2 dlaždice
        /// ucpávají dva nepřátelské terče (stojící nepřítel blokuje tvrdě, pravidlo 3.4/4.4).
        /// Bojovníci s útokem za pohybu je zničí a projdou do cíle za chodbou.
        /// </summary>
        [Fact]
        public void BlockedGroup_AttacksBlockers_AndPasses()
        {
            Simulation simulation = CreateCorridor(out List<Entity> warriors, out List<Entity> blockers);
            World world = simulation.World;

            simulation.AttackMove(Me, 80, RouteY, warriors.ToArray());
            simulation.RunUntil(() => blockers.All(b => !world.IsAlive(b)), 1500, "bojovníci zničí blokující terče");
            simulation.RunUntil(() => warriors.All(w => !w.HasMoveTarget), 1500, "bojovníci projdou chodbou do cíle");

            foreach (Entity warrior in warriors)
            {
                Assert.True(warrior.Position.X > Fix.FromInt(WallEnd + 1), "Bojovník neprošel chodbou.");
            }
        }

        /// <summary>
        /// <see cref="MoveCommand"/> ve STEJNÉ situaci neútočí (pravidlo 4.5a): bojovníci
        /// tlačí na blokující terče, nikdy nezaútočí, terče mají plné životy a rozkaz pohybu
        /// pořád platí (zablokovaní tlačí dál, nevzdávají ho).
        /// </summary>
        [Fact]
        public void MoveCommand_InSameSituation_NeverAttacks()
        {
            Simulation simulation = CreateCorridor(out List<Entity> warriors, out List<Entity> blockers);
            simulation.MoveTo(Me, 80, RouteY, warriors.ToArray());

            for (int tick = 0; tick < 400; tick++)
            {
                simulation.Run(1);
                Assert.All(warriors, w => Assert.Equal(AttackMode.None, w.Combatant!.Mode));
            }

            Assert.All(blockers, b => Assert.Equal(Fix.FromInt(500), b.Hp()));
            Assert.All(warriors, w => Assert.True(w.HasMoveTarget, "Zablokovaný bojovník vzdal rozkaz pohybu."));
            Assert.All(warriors, w => Assert.True(w.Position.X < Fix.FromInt(WallStart + 1), "Bojovník prošel přes nepřátele."));
        }

        /// <summary>
        /// Bojovník zblízka při útoku za pohybu ignoruje letce (pravidlo „Cíle útoku“):
        /// projde kolem nepřátelského letce, nikdy na něj neútočí a dojde do cíle.
        /// Střelec se stejným rozkazem letce napadne (na dálku smí i na letce).
        /// </summary>
        [Fact]
        public void MeleeIgnoresFlyers_ButRangedAttacksThem()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity warrior = world.Spawn(Me, "elves_warrior", 20, RouteY);
            Entity flyer = world.Spawn(Foe, CombatWorld.AirMelee, 32, RouteY + 2);

            simulation.AttackMove(Me, 60, RouteY, warrior);
            simulation.RunUntil(() =>
            {
                Assert.Equal(AttackMode.None, warrior.Combatant!.Mode);
                return !warrior.HasMoveTarget;
            }, 600, "bojovník dojde do cíle");
            Assert.Equal(Fix.FromInt(300), flyer.Hp());

            Entity archer = world.Spawn(Me, "elves_archer", 20, RouteY);
            simulation.AttackMove(Me, 60, RouteY, archer);
            simulation.RunUntil(() => flyer.Hp() < Fix.FromInt(300), 300, "střelec letce napadne");
        }

        /// <summary>
        /// Limit pronásledování (PROVIZORNÍ 8 dlaždic od místa zpozorování): bojovník
        /// zpozoruje nepřítele, který mu kolmo od trasy utíká (pomaleji, ale s náskokem). Odejde
        /// za ním nejvýš o limit, pak ho pustí, už se za ním nevrhne znovu (přeskakuje ho)
        /// a dojde do cíle. Proč: skupina nesmí kvůli každému nepříteli opustit hlavní cíl.
        /// </summary>
        [Fact]
        public void ChaseLimit_LetsFleeingTargetGo_AndContinuesToGoal()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity warrior = world.Spawn(Me, "elves_warrior", 20, RouteY);
            // Terč (rychlost ¼) utíká pomaleji než bojovník (3/10): zůstane v dohledu,
            // ale bojovník ho do limitu 8 dlaždic nedožene (náskok ~4,8 dlaždice se
            // zmenšuje jen o 0,05 za krok).
            Entity runner = world.Spawn(Foe, CombatWorld.Dummy, 24, RouteY + 4);

            int tick = world.CurrentTick;
            simulation.Step(new List<Command>
            {
                new AttackMoveCommand(Me, tick, warrior.Id, new TileCoord(100, RouteY).Center),
                new MoveCommand(Foe, tick, runner.Id, new TileCoord(24, 126).Center),
            });
            Assert.Equal(runner.Id, warrior.Combatant!.TargetId);
            Assert.Equal(AttackMode.AttackMove, warrior.Combatant.Mode);
            FixVec2 spot = warrior.Combatant.Guard;

            Fix farthest = Fix.Zero;
            bool released = false;
            simulation.RunUntil(() =>
            {
                if (warrior.Combatant.IgnoredTarget == runner.Id)
                {
                    released = true;
                }
                else if (!released)
                {
                    // Odchylka od trasy se měří jen během pronásledování (pak jde do cíle;
                    // po příchodu rozkaz skončí a puštěný cíl se zapomene).
                    farthest = Fix.Max(farthest, FixVec2.Distance(warrior.Position, spot));
                }

                if (released)
                {
                    Assert.NotEqual(runner.Id, warrior.Combatant.TargetId);
                }

                return released && !warrior.HasMoveTarget;
            }, 1500, "bojovník pustí cíl a dojde do cíle");

            Assert.True(farthest <= Fix.FromInt(ChaseLimit) + Fix.One, "Bojovník odešel od místa zpozorování o " + farthest + " dlaždic.");
            Assert.True(farthest > Fix.FromInt(ChaseLimit - 2), "Bojovník za cílem skoro nešel – test nic neověřuje.");
            Assert.True(world.IsAlive(runner));
            Assert.True(FixVec2.Distance(warrior.Position, new TileCoord(100, RouteY).Center) <= ArrivalTolerance);
        }

        /// <summary>
        /// Výběr cíle (PROVIZORNÍ, rozhodnuto 12/2026 pro oba druhy útoku): nepřítel, který
        /// útočí na náš tým, má přednost před bližším nepřítelem, který neútočí. Platí pro
        /// automatický útok stojící jednotky i pro útok za pohybu.
        /// </summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TargetSelection_PrefersEnemiesAttackingOurTeam(bool attackMove)
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;

            // Dělo a jeho oběť vzniknou dřív (nižší ID): v kroku souboje dělo
            // svou oběť napadne dřív, než si střelec vybírá cíl.
            Entity glass = world.Spawn(Foe, CombatWorld.Glass, 46, 44);
            world.Spawn(Me, CombatWorld.Dummy, 48, 44);
            Entity archer = world.Spawn(Me, "elves_archer", 40, 40);
            Entity nearer = world.Spawn(Foe, CombatWorld.Dummy, 43, 40);

            if (attackMove)
            {
                simulation.AttackMove(Me, 80, 40, archer);
            }
            else
            {
                simulation.Run(1);
            }

            Assert.True(FixVec2.Distance(archer.Position, nearer.Position) < FixVec2.Distance(archer.Position, glass.Position));
            Assert.Equal(glass.Id, archer.Combatant!.TargetId);
        }

        /// <summary>
        /// Stavitel má útok, takže při útoku za pohybu útočí jako ostatní jednotky
        /// (rozhodnuto 12/2026): zpozoruje nepřítele u trasy a zaútočí na něj.
        /// Proč: útok za pohybu je příkaz hráče k útoku – výjimka „stavitelé útočí jen
        /// na příkaz“ (úkol 5.1) se týká jen samovolného útoku stojící jednotky.
        /// </summary>
        [Fact]
        public void Builder_AttacksLikeOtherUnits()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity builder = world.Spawn(Me, "elves_builder", 20, RouteY);
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 30, RouteY + 2);

            simulation.AttackMove(Me, 50, RouteY, builder);
            simulation.RunUntil(() => dummy.Hp() < Fix.FromInt(500), 600, "stavitel zaútočí na terč");
            Assert.Equal(AttackMode.AttackMove, builder.Combatant!.Mode);
            Assert.Equal(dummy.Id, builder.Combatant.TargetId);
        }

        /// <summary>
        /// Jednotka bez útoku (poškození 0) při útoku za pohybu jen jde: nepřítele u trasy
        /// nenapadne a dojde do cíle.
        /// </summary>
        [Fact]
        public void UnitWithoutAttack_OnlyWalks()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity harmless = world.Spawn(Me, CombatWorld.Dummy, 20, RouteY);
            Entity enemy = world.Spawn(Foe, CombatWorld.Dummy, 30, RouteY + 2);

            simulation.AttackMove(Me, 50, RouteY, harmless);
            simulation.RunUntil(() =>
            {
                Assert.Equal(AttackMode.None, harmless.Combatant!.Mode);
                return !harmless.HasMoveTarget;
            }, 900, "jednotka bez útoku dojde do cíle");
            Assert.Equal(Fix.FromInt(500), enemy.Hp());
        }

        /// <summary>
        /// TEST DETERMINISMU: dvě simulace se stejným seedem a útokem za pohybu mají po
        /// 1 200 krocích v každém kroku stejný hash; boj opravdu proběhl (nepřátelé padli).
        /// </summary>
        [Fact]
        public void AttackMoveBattle_IsDeterministic()
        {
            Simulation first = CreateField(9, out List<Entity> mine, out List<Entity> foes);
            Simulation second = CreateField(9, out _, out _);
            var orders = new List<Command> { new AttackMoveCommand(Me, 0, CombatWorld.Ids(mine.ToArray()), new TileCoord(100, RouteY).Center) };

            for (int tick = 0; tick < 1200; tick++)
            {
                IReadOnlyList<Command> commands = tick == 0 ? orders : System.Array.Empty<Command>();
                first.Step(commands);
                second.Step(commands);
                Assert.Equal(first.World.ComputeHash(), second.World.ComputeHash());
            }

            Assert.True(foes.Count(f => first.World.IsAlive(f)) < foes.Count, "Nikdo nepadl – test nic neověřuje.");
        }

        /// <summary>
        /// Uložení hry UPROSTŘED BOJE útoku za pohybu (cíle v režimu útoku za pohybu,
        /// místa zpozorování, cílové body rozkazu): hash po načtení je stejný a obě
        /// simulace pak běží 600 kroků naprosto stejně.
        /// </summary>
        [Fact]
        public void Snapshot_MidAttackMove_RestoresIdentically()
        {
            Simulation original = CreateField(4, out List<Entity> mine, out _);
            original.AttackMove(Me, 100, RouteY, mine.ToArray());
            original.RunUntil(() => mine.Any(u => original.World.IsAlive(u) && u.Combatant!.Mode == AttackMode.AttackMove), 600, "boj začne");
            original.Run(10);

            Assert.Contains(original.World.Entities, e => e.Combatant != null && e.Combatant.HasAttackMove);
            Assert.Contains(original.World.Entities, e => e.Combatant != null && e.Combatant.Mode == AttackMode.AttackMove);

            var loaded = new Simulation(CombatSnapshot.RoundTrip(original.World));
            Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());
            for (int tick = 0; tick < 600; tick++)
            {
                original.Step(System.Array.Empty<Command>());
                loaded.Step(System.Array.Empty<Command>());
                Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());
            }
        }

        /// <summary>
        /// Otevřené pole: 8 elfích bojovníků a 4 střelci vlevo, oddíl nemrtvých
        /// (4 bojovníci, 2 střelci) uprostřed trasy k bodu [100, 60].
        /// </summary>
        private static Simulation CreateField(ulong seed, out List<Entity> mine, out List<Entity> foes)
        {
            Simulation simulation = CombatWorld.Create(seed);
            World world = simulation.World;
            mine = new List<Entity>();
            foes = new List<Entity>();
            for (int i = 0; i < 12; i++)
            {
                mine.Add(world.Spawn(Me, i < 8 ? "elves_warrior" : "elves_archer", 18 + (i % 4), RouteY - 2 + (i / 4)));
            }

            for (int i = 0; i < 6; i++)
            {
                foes.Add(world.Spawn(Foe, i < 4 ? "undead_warrior" : "undead_archer", 60 + (i % 2), RouteY - 2 + (i / 2)));
            }

            return simulation;
        }

        /// <summary>
        /// Chodba: zeď ve sloupcích 50–52 přes celou mapu, průchod jen v řadách 60–61.
        /// V průchodu stojí dva nepřátelské terče (bez útoku), před zdí čtyři elfí bojovníci.
        /// </summary>
        private static Simulation CreateCorridor(out List<Entity> warriors, out List<Entity> blockers)
        {
            Simulation simulation = CombatWorld.CreateOnTerrain(
                (x, y) => x >= WallStart && x <= WallEnd && (y < RouteY || y > RouteY + 1) ? '#' : '.',
                "normal",
                1,
                0,
                1);
            World world = simulation.World;
            blockers = new List<Entity>
            {
                world.Spawn(Foe, CombatWorld.Dummy, 51, RouteY),
                world.Spawn(Foe, CombatWorld.Dummy, 51, RouteY + 1),
            };
            warriors = new List<Entity>();
            for (int i = 0; i < 4; i++)
            {
                warriors.Add(world.Spawn(Me, "elves_warrior", 40, RouteY - 1 + i));
            }

            return simulation;
        }

        /// <summary>Jednotky ze seznamu, které ještě žijí.</summary>
        private static List<Entity> Alive(World world, List<Entity> units) => units.Where(u => world.IsAlive(u)).ToList();
    }
}
