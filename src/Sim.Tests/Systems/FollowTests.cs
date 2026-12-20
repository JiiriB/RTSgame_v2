using System;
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
    /// Následování spřátelené jednotky (úkol 5.5, <see cref="FollowCommand"/>): zastavení
    /// u cíle a hystereze „stůj–jdi“, hledání cesty, skupina kolem cíle, spojenec
    /// a odmítnuté cíle, žádný útok, smrt cíle, konec příkazem, řetěz a kruh, jiný
    /// způsob pohybu, bod shromáždění na jednotce, determinismus a uložení hry.
    /// </summary>
    /// <remarks>
    /// Vzdálenost se v testech měří stejně jako v simulaci: OD OKRAJE K OKRAJI
    /// (vzdálenost středů minus oba kolizní poloměry). Testovací jednotky mají
    /// poloměr 2/5, takže okraj 2 dlaždice = středy 2,8 dlaždice od sebe.
    /// </remarks>
    public class FollowTests
    {
        /// <summary>Hráč 0 – v týmových scénách spojenec hráče 1.</summary>
        private const int Me = 0;

        /// <summary>Hráč 1 – ve scénách dvou hráčů nepřítel.</summary>
        private const int Foe = 1;

        /// <summary>Zastavení u cíle (<c>follow.distance_tiles</c> ve skutečných datech).</summary>
        private static readonly Fix StopDistance = Fix.FromInt(2);

        /// <summary>Opětovný rozchod (<c>follow.resume_tiles</c> ve skutečných datech).</summary>
        private static readonly Fix ResumeDistance = Fix.FromInt(4);

        /// <summary>Překryv do 1/16 dlaždice se nepočítá (CLAUDE.md, test hustoty).</summary>
        private static readonly Fix OverlapTolerance = Fix.FromFraction(1, 16);

        /// <summary>
        /// HLAVNÍ TEST: jednotka dojde k cíli a zastaví ve vzdálenosti
        /// <c>follow.distance_tiles</c> (ne dál, ani se do cíle nezaboří).
        /// Pak hystereze: cíl popojde tak, že je blíž než <c>resume_tiles</c> –
        /// jednotka stojí (žádné kmitání); cíl odejde dál – jednotka vyrazí a dojde ho.
        /// </summary>
        [Fact]
        public void Follower_StopsAtDistance_ResumesOnlyBeyondResumeDistance()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity target = world.Spawn(Me, CombatWorld.Dummy, 60, 60);
            Entity follower = world.Spawn(Me, CombatWorld.Fighter, 40, 60);
            simulation.Run(1);

            simulation.Follow(Me, target, follower);
            Assert.NotNull(follower.Follow);
            Assert.True(follower.HasMoveTarget);
            simulation.RunUntil(() => !follower.HasMoveTarget, 300, "jednotka dojde k cíli");

            Fix gap = Edge(follower, target);
            Assert.True(gap <= StopDistance, "Zastavila dál než distance_tiles: " + gap);
            Assert.True(gap > Fix.FromFraction(3, 2), "Zastavila zbytečně blízko cíle: " + gap);

            // Cíl popojde o dlaždici – je dál než 2, ale blíž než 4: jednotka stojí.
            simulation.MoveTo(Me, 61, 60, target);
            for (int tick = 0; tick < 80; tick++)
            {
                simulation.Run(1);
                Assert.False(follower.HasMoveTarget, "Jednotka vyrazila, i když je cíl blíž než resume_tiles (kmitání).");
            }

            Assert.True(Edge(follower, target) > StopDistance, "Test nic neověřuje – cíl je pořád v distance_tiles.");

            // Cíl odejde daleko: jednotka vyrazí a dojde ho.
            simulation.MoveTo(Me, 75, 60, target);
            simulation.RunUntil(() => follower.HasMoveTarget, 100, "jednotka vyrazí za vzdalujícím se cílem");
            simulation.RunUntil(() => !target.HasMoveTarget && !follower.HasMoveTarget, 400, "cíl i jednotka zastaví");
            Assert.True(Edge(follower, target) <= StopDistance);
            Assert.NotNull(follower.Follow);
        }

        /// <summary>
        /// Následování používá standardní hledání cesty: cíl je za zdí přes celou
        /// mapu s jediným průchodem – jednotka zeď obejde průchodem a dojde k cíli.
        /// </summary>
        [Fact]
        public void Follower_FindsPathAroundWall()
        {
            Simulation simulation = CombatWorld.CreateOnTerrain(
                (x, y) => x == 50 && (y < 88 || y > 91) ? '#' : '.', "normal", 1, 0, 1);
            World world = simulation.World;
            Entity target = world.Spawn(Me, CombatWorld.Dummy, 60, 60);
            Entity follower = world.Spawn(Me, CombatWorld.Fighter, 40, 60);
            simulation.Run(1);

            simulation.Follow(Me, target, follower);
            simulation.RunUntil(() => !follower.HasMoveTarget && Edge(follower, target) <= StopDistance, 1500, "jednotka obejde zeď k cíli");
            Assert.True(follower.Position.X > Fix.FromInt(51), "Jednotka zůstala před zdí.");
        }

        /// <summary>
        /// Skupina 10 jednotek jednoho příkazu se kolem cíle rozmístí bez překryvu
        /// (cílová místa kolem cíle, jeden rozkaz). Pak cíl projde mezi svými stojícími
        /// následovníky – ti mu uhnou a cíl dojde, kam měl.
        /// </summary>
        [Fact]
        public void GroupOfTen_SpreadsAroundTarget_AndLetsTargetPass()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity target = world.Spawn(Me, CombatWorld.Dummy, 60, 60);
            var followers = new List<Entity>();
            for (int i = 0; i < 10; i++)
            {
                followers.Add(world.Spawn(Me, CombatWorld.Fighter, 30 + (i % 5), 58 + (i / 5)));
            }

            simulation.Run(1);
            simulation.Follow(Me, target, followers.ToArray());
            int orderId = followers[0].Follow!.OrderId;
            Assert.All(followers, f => Assert.Equal(orderId, f.Follow!.OrderId));

            simulation.RunUntil(() => followers.All(f => !f.HasMoveTarget && !f.HasHome), 800, "skupina se usadí kolem cíle");
            simulation.Run(50);
            AssertNoOverlap(followers.Append(target).ToList());
            Assert.All(followers, f => Assert.True(Edge(f, target) <= ResumeDistance + Fix.One, "Jednotka zůstala daleko od cíle: " + Edge(f, target)));

            // Cíl projde skupinou na druhou stranu (následovníci stojí i na východě).
            simulation.MoveTo(Me, 72, 60, target);
            simulation.RunUntil(() => !target.HasMoveTarget, 400, "cíl projde mezi svými následovníky");
            Assert.True(FixVec2.Distance(target.Position, new TileCoord(72, 60).Center) <= Fix.One, "Cíl nedošel, kam měl.");

            simulation.RunUntil(() => followers.All(f => !f.HasMoveTarget && !f.HasHome), 800, "skupina se znovu usadí");
            simulation.Run(50);
            AssertNoOverlap(followers.Append(target).ToList());
            Assert.All(followers, f => Assert.True(Edge(f, target) <= ResumeDistance + Fix.One));
        }

        /// <summary>
        /// Spojenec: jednotka následuje spojeneckou jednotku stejně jako vlastní.
        /// Příkaz na nepřítele, budovu, ložisko a jednotku samu sebe se odmítne
        /// s hláškou <see cref="NotificationKind.CommandRejected"/> a běžící
        /// následování nezmění.
        /// </summary>
        [Fact]
        public void AllyIsFollowed_InvalidTargetsAreRejected()
        {
            Simulation simulation = CombatWorld.Create(1, 0, 0, 1);
            World world = simulation.World;
            const int ally = 1;
            const int enemy = 2;
            Entity allyUnit = world.Spawn(ally, CombatWorld.Dummy, 60, 60);
            Entity follower = world.Spawn(Me, CombatWorld.Fighter, 40, 60);
            Entity enemyUnit = world.Spawn(enemy, CombatWorld.Dummy, 44, 66);
            Building building = world.Place(Me, CombatWorld.TestBarracks, 30, 70);
            ResourceDeposit deposit = world.CreateDeposit(CombatWorld.Data.GetDepositType("tree"), new TileCoord(42, 64));
            simulation.Run(1);

            simulation.Follow(Me, allyUnit, follower);
            simulation.RunUntil(() => !follower.HasMoveTarget, 300, "jednotka dojde ke spojenci");
            Assert.True(Edge(follower, allyUnit) <= StopDistance);
            Assert.Equal(allyUnit.Id, follower.Follow!.TargetId);

            foreach (EntityId invalid in new[] { enemyUnit.Id, building.Id, deposit.Id, follower.Id })
            {
                Assert.False(new FollowCommand(Me, world.CurrentTick, follower.Id, invalid).IsValid(world));
                simulation.Order(tick => new FollowCommand(Me, tick, follower.Id, invalid));
                Assert.Contains(world.Notifications, n => n.Kind == NotificationKind.CommandRejected && n.PlayerId == Me && n.Subject == invalid);
                Assert.Equal(allyUnit.Id, follower.Follow!.TargetId);
            }
        }

        /// <summary>
        /// Bez útoku: následující bojovník a střelec projdou kolem nepřátel v dohledu
        /// a nezaútočí – ani za chůze, ani když stojí u cíle vedle nepřítele.
        /// </summary>
        [Fact]
        public void Followers_DoNotAttackEnemies_WalkingOrStanding()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity target = world.Spawn(Me, CombatWorld.Dummy, 30, 60);
            Entity fighter = world.Spawn(Me, CombatWorld.Fighter, 27, 58);
            Entity shooter = world.Spawn(Me, CombatWorld.Shooter, 27, 62);
            Entity passed = world.Spawn(Foe, CombatWorld.Dummy, 50, 65);
            Entity nearGoal = world.Spawn(Foe, CombatWorld.Dummy, 70, 56);
            simulation.Run(1);

            simulation.Follow(Me, target, fighter, shooter);
            simulation.MoveTo(Me, 70, 60, target);
            for (int tick = 0; tick < 600; tick++)
            {
                simulation.Run(1);
                Assert.False(fighter.Combatant!.HasTarget, "Následující bojovník zaútočil.");
                Assert.False(shooter.Combatant!.HasTarget, "Následující střelec zaútočil.");
            }

            Assert.False(target.HasMoveTarget, "Cíl nedošel – test nic neověřuje.");
            Assert.True(Edge(fighter, target) <= ResumeDistance && Edge(shooter, target) <= ResumeDistance, "Následovníci nedošli k cíli.");
            Assert.True(FixVec2.Distance(shooter.Position, nearGoal.Position) <= Fix.FromInt(CombatWorld.ShooterRange + 2), "Nepřítel není na dostřel – test nic neověřuje.");
            Assert.Equal(Fix.FromInt(500), passed.Hp());
            Assert.Equal(Fix.FromInt(500), nearGoal.Hp());
        }

        /// <summary>
        /// Zablokovaný nepřáteli: cíl je za chodbou, kterou zatarasili nepřátelé.
        /// Následující jednotka tlačí dál (rozkaz nevzdá – jako <c>MoveCommand</c>, 4.5a)
        /// a nezaútočí.
        /// </summary>
        [Fact]
        public void BlockedByEnemies_PushesOn_DoesNotAttack()
        {
            Simulation simulation = CombatWorld.CreateOnTerrain(
                (x, y) => x >= 50 && x <= 55 && y != 60 && y != 61 ? '#' : '.', "normal", 1, 0, 1);
            World world = simulation.World;
            Entity target = world.Spawn(Me, CombatWorld.Dummy, 62, 60);
            Entity follower = world.Spawn(Me, CombatWorld.Fighter, 40, 60);
            Entity blockA = world.Spawn(Foe, CombatWorld.Dummy, 52, 60);
            Entity blockB = world.Spawn(Foe, CombatWorld.Dummy, 52, 61);
            simulation.Run(1);

            simulation.Follow(Me, target, follower);
            for (int tick = 0; tick < 600; tick++)
            {
                simulation.Run(1);
                Assert.False(follower.Combatant!.HasTarget, "Zablokovaná jednotka zaútočila.");
            }

            Assert.True(follower.HasMoveTarget, "Zablokovaná jednotka rozkaz vzdala.");
            Assert.NotNull(follower.Follow);
            Assert.True(follower.Position.X > Fix.FromInt(48) && follower.Position.X < Fix.FromInt(52), "Jednotka netlačí do zablokované chodby.");
            Assert.Equal(Fix.FromInt(500), blockA.Hp());
            Assert.Equal(Fix.FromInt(500), blockB.Hp());
        }

        /// <summary>
        /// Smrt cíle: následovník stojí u cíle a nepřítel cíl zabije. Následovník
        /// (který do té doby neútočil) už na místě smrti je (blíž než distance_tiles) –
        /// nikam nejde, stane se z něj obyčejná stojící jednotka a jako taková sama
        /// napadne nepřítele (automatický útok 5.1). Kdyby šel „přesně“ na místo smrti,
        /// tlačil by se do vraha, který tam stojí, a jako jdoucí jednotka by se nebránil.
        /// </summary>
        [Fact]
        public void TargetDies_FollowerAtTargetStaysAndAutoAttacks()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity target = world.Spawn(Me, CombatWorld.Dummy, 60, 60);
            Entity follower = world.Spawn(Me, CombatWorld.Fighter, 40, 60);
            simulation.Run(1);
            simulation.Follow(Me, target, follower);
            simulation.RunUntil(() => !follower.HasMoveTarget, 300, "jednotka dojde k cíli");

            Entity killer = world.Spawn(Foe, CombatWorld.Fighter, 66, 60);
            simulation.Run(1);
            simulation.Attack(Foe, target, killer);
            FixVec2 deathPlace = target.Position;
            while (world.IsAlive(target))
            {
                Assert.True(world.CurrentTick < 2000, "Cíl nezemřel.");
                deathPlace = target.Position;
                simulation.Run(1);
                Assert.True(!world.IsAlive(target) || !follower.Combatant!.HasTarget, "Následovník zaútočil, dokud cíl žil.");
            }

            // Smrt se pozná v dalším kroku (cíl zmizí na konci souboje).
            Assert.Equal(deathPlace, follower.Follow!.LastKnown);
            simulation.Run(1);
            Assert.Null(follower.Follow);
            // Pohne se jen tehdy, když už útočí (pronásleduje vraha), ne kvůli cestě na místo smrti.
            Assert.True(!follower.HasMoveTarget || follower.Combatant!.HasTarget, "Následovník u cíle zbytečně někam jde.");
            Assert.True(FixVec2.Distance(follower.Position, deathPlace) <= Fix.FromInt(3), "Následovník nestál u cíle – test nic neověřuje.");

            simulation.RunUntil(() => follower.Combatant!.HasTarget, 50, "z následovníka je stojící jednotka, která sama napadne nepřítele");
            Assert.Equal(killer.Id, follower.Combatant!.TargetId);
            Assert.Equal(AttackMode.Auto, follower.Combatant.Mode);
        }

        /// <summary>
        /// Cíl zemře, když jsou následovníci daleko: dojdou na místo smrti (ne k jinému
        /// objektu – k vrahovi ani k jiné vlastní jednotce) a zastaví.
        /// </summary>
        [Fact]
        public void TargetDiesWhileFollowersFar_TheyGoToDeathPlace()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity target = world.Spawn(Me, CombatWorld.Dummy, 90, 60);
            Entity other = world.Spawn(Me, CombatWorld.Dummy, 60, 40);
            Entity killer = world.Spawn(Foe, CombatWorld.Fighter, 93, 60);
            Entity first = world.Spawn(Me, CombatWorld.Fighter, 20, 60);
            Entity second = world.Spawn(Me, CombatWorld.Shooter, 20, 62);
            simulation.Run(1);

            simulation.Follow(Me, target, first, second);
            simulation.Attack(Foe, target, killer);
            simulation.RunUntil(() => !world.IsAlive(target), 300, "nepřítel cíl zabije");
            FixVec2 deathPlace = target.Position;
            Assert.True(FixVec2.Distance(first.Position, deathPlace) > Fix.FromInt(30), "Následovníci nejsou daleko – test nic neověřuje.");

            // Vrah odejde – jinak by následovníci po příchodu bojovali a test by měřil boj.
            simulation.MoveTo(Foe, 120, 120, killer);
            simulation.RunUntil(() => !first.HasMoveTarget && !second.HasMoveTarget, 600, "následovníci dojdou na místo smrti");
            Assert.Null(first.Follow);
            Assert.Null(second.Follow);
            Assert.True(FixVec2.Distance(first.Position, deathPlace) <= Fix.FromInt(2), "První nedošel na místo smrti.");
            Assert.True(FixVec2.Distance(second.Position, deathPlace) <= Fix.FromInt(2), "Druhý nedošel na místo smrti.");
            Assert.True(FixVec2.Distance(first.Position, other.Position) > Fix.FromInt(10));
        }

        /// <summary>
        /// Konec příkazem: <c>MoveCommand</c>, <c>StopCommand</c>, <c>AttackCommand</c>
        /// a nové <c>FollowCommand</c> následování ukončí (nové ho nahradí).
        /// </summary>
        [Theory]
        [InlineData("move")]
        [InlineData("stop")]
        [InlineData("attack")]
        [InlineData("attack_move")]
        [InlineData("follow")]
        public void OtherCommand_EndsFollowing(string command)
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity target = world.Spawn(Me, CombatWorld.Dummy, 60, 60);
            Entity other = world.Spawn(Me, CombatWorld.Dummy, 30, 70);
            Entity follower = world.Spawn(Me, CombatWorld.Fighter, 40, 60);
            Entity enemy = world.Spawn(Foe, CombatWorld.Dummy, 44, 64);
            simulation.Run(1);
            simulation.Follow(Me, target, follower);
            simulation.Run(5);
            Assert.NotNull(follower.Follow);

            switch (command)
            {
                case "move":
                    simulation.MoveTo(Me, 40, 80, follower);
                    break;
                case "stop":
                    simulation.Order(tick => new StopCommand(Me, tick, follower.Id));
                    break;
                case "attack":
                    simulation.Attack(Me, enemy, follower);
                    break;
                case "attack_move":
                    simulation.AttackMove(Me, 40, 80, follower);
                    break;
                default:
                    simulation.Follow(Me, other, follower);
                    break;
            }

            if (command == "follow")
            {
                Assert.Equal(other.Id, follower.Follow!.TargetId);
            }
            else
            {
                Assert.Null(follower.Follow);
            }

            // Ani o pár kroků později se následování neobnoví (stav se nikde nevrací).
            simulation.Run(20);
            Assert.True(command == "follow" ? follower.Follow!.TargetId == other.Id : follower.Follow == null);
        }

        /// <summary>
        /// Stavitel smí následovat: následování zruší těžbu (stavitel přestane těžit
        /// a jde za cílem). Náklad mu zůstane.
        /// </summary>
        [Fact]
        public void Builder_StopsGatheringWhenFollowing()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity builder = world.Spawn(Me, "elves_builder", 40, 60);
            Entity target = world.Spawn(Me, CombatWorld.Dummy, 60, 60);
            ResourceDeposit tree = world.CreateDeposit(CombatWorld.Data.GetDepositType("tree"), new TileCoord(42, 60));
            simulation.Run(1);

            simulation.Order(tick => new GatherCommand(Me, tick, builder.Id, tree.Id));
            simulation.RunUntil(() => builder.Gatherer!.Phase == GatherPhase.Gathering, 100, "stavitel začne těžit");
            simulation.Run(10);

            simulation.Follow(Me, target, builder);
            Assert.Equal(GatherPhase.Idle, builder.Gatherer!.Phase);
            simulation.RunUntil(() => !builder.HasMoveTarget, 300, "stavitel dojde k cíli");
            Assert.True(Edge(builder, target) <= StopDistance);
            Assert.Equal(GatherPhase.Idle, builder.Gatherer.Phase);
        }

        /// <summary>
        /// Řetěz: A následuje B, B následuje C; C odejde daleko – celý řetěz jde za ním.
        /// </summary>
        [Fact]
        public void Chain_MovesAfterLastTarget()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity c = world.Spawn(Me, CombatWorld.Dummy, 60, 60);
            Entity b = world.Spawn(Me, CombatWorld.Fighter, 50, 60);
            Entity a = world.Spawn(Me, CombatWorld.Fighter, 40, 60);
            simulation.Run(1);

            simulation.Follow(Me, b, a);
            simulation.Follow(Me, c, b);
            simulation.MoveTo(Me, 60, 95, c);
            simulation.RunUntil(() => !c.HasMoveTarget && !b.HasMoveTarget && !a.HasMoveTarget && world.CurrentTick > 200, 1500, "řetěz se usadí");

            Assert.True(Edge(b, c) <= StopDistance, "B nedošel k C.");
            Assert.True(Edge(a, b) <= ResumeDistance, "A zůstal daleko od B.");
            Assert.True(a.Position.Y > Fix.FromInt(85), "A nešel za řetězem.");
        }

        /// <summary>
        /// Kruh: A následuje B a B následuje A. Nesmí uváznout ani kmitat – obě jdou
        /// k sobě, zastaví u sebe a pak stojí.
        /// </summary>
        [Fact]
        public void Circle_SettlesWithoutOscillation()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity a = world.Spawn(Me, CombatWorld.Fighter, 40, 60);
            Entity b = world.Spawn(Me, CombatWorld.Fighter, 52, 64);
            simulation.Run(1);

            simulation.Follow(Me, b, a);
            simulation.Follow(Me, a, b);
            simulation.RunUntil(() => !a.HasMoveTarget && !b.HasMoveTarget, 300, "kruh se zastaví");
            Assert.True(Edge(a, b) <= StopDistance);

            for (int tick = 0; tick < 200; tick++)
            {
                simulation.Run(1);
                Assert.False(a.HasMoveTarget || b.HasMoveTarget, "Kruh kmitá.");
            }

            Assert.NotNull(a.Follow);
            Assert.NotNull(b.Follow);
        }

        /// <summary>
        /// Rozdílné způsoby pohybu: pozemní jednotka následuje letce, který přeletí
        /// nad jezero. Dojde co nejblíž (na břeh) a čeká; když letec přeletí na souš
        /// na druhé straně, jezero obejde a dojde k němu.
        /// </summary>
        [Fact]
        public void GroundFollowsFlyerOverLake_GoesAsCloseAsPossible_ThenContinues()
        {
            Simulation simulation = CombatWorld.CreateOnTerrain(
                (x, y) => x >= 50 && x <= 70 && y >= 40 && y <= 80 ? 'W' : '.', "normal", 1, 0, 1);
            World world = simulation.World;
            Entity flyer = world.Spawn(Me, CombatWorld.AirMelee, 40, 60);
            Entity follower = world.Spawn(Me, CombatWorld.Fighter, 30, 60);
            simulation.Run(1);

            simulation.Follow(Me, flyer, follower);
            simulation.MoveTo(Me, 60, 60, flyer);
            simulation.RunUntil(() => !flyer.HasMoveTarget, 200, "letec doletí nad jezero");
            simulation.RunUntil(() => !follower.HasMoveTarget, 300, "pozemní jednotka dojde na břeh");
            Assert.True(follower.Position.X < Fix.FromInt(50) && follower.Position.X > Fix.FromInt(45), "Jednotka nestojí na břehu: " + follower.Position);
            simulation.Run(100);
            Assert.False(follower.HasMoveTarget, "Jednotka u nedosažitelného cíle znovu a znovu plánuje.");

            simulation.MoveTo(Me, 60, 90, flyer);
            simulation.RunUntil(() => !follower.HasMoveTarget && !flyer.HasMoveTarget && Edge(follower, flyer) <= StopDistance, 1500, "jednotka obejde jezero k letci");
            Assert.NotNull(follower.Follow);
        }

        /// <summary>
        /// Bod shromáždění na vlastní jednotce: nově vyrobená bojová jednotka ji
        /// následuje (vlastní rozkaz, společná cílová místa budovy), i když se cíl
        /// pohybuje; bod se s cílem posouvá.
        /// </summary>
        [Fact]
        public void RallyOnOwnUnit_NewUnitFollowsIt()
        {
            Simulation simulation = CombatWorld.CreateWith("high", 1);
            World world = simulation.World;
            Building barracks = world.Place(Me, CombatWorld.TestBarracks, 20, 60);
            Entity target = world.Spawn(Me, CombatWorld.Dummy, 40, 70);
            simulation.Run(1);

            SetRally(simulation, barracks, target.Id);
            Assert.Equal(target.Id, barracks.RallyTargetId);
            simulation.MoveTo(Me, 50, 90, target);

            simulation.Order(tick => new ProduceUnitCommand(Me, tick, barracks.Id, CombatWorld.Fighter));
            Entity fighter = WaitForUnit(simulation, CombatWorld.Fighter, 200);
            Assert.Equal(target.Id, fighter.Follow!.TargetId);
            Assert.Equal(barracks.RallyArrivalGroup, fighter.Follow.ArrivalGroupId);
            Assert.Equal(fighter.Follow.OrderId, fighter.MoveOrderId);
            Assert.False(fighter.Combatant!.HasAttackMove);

            simulation.RunUntil(() => !target.HasMoveTarget && !fighter.HasMoveTarget && Edge(fighter, target) <= StopDistance, 800, "nová jednotka dojde k pohybujícímu se cíli");
            Assert.Equal(target.Position, barracks.RallyPoint);
        }

        /// <summary>
        /// Bod shromáždění na spojenecké jednotce: nově vyrobený STAVITEL (hlavní budova)
        /// ji následuje. Když cíl zemře, bod se změní na bod na zemi v místě smrti a další
        /// nová jednotka jde tam (nikoho nenásleduje).
        /// </summary>
        [Fact]
        public void RallyOnAllyUnit_BuilderFollows_TargetDeathTurnsRallyIntoGroundPoint()
        {
            Simulation simulation = CombatWorld.CreateWith("high", 1, 0, 0, 1);
            World world = simulation.World;
            const int ally = 1;
            const int enemy = 2;
            Building main = world.Place(Me, "elves_main_building", 20, 60);
            Entity target = world.Spawn(ally, CombatWorld.Dummy, 40, 70);
            simulation.Run(1);

            SetRally(simulation, main, target.Id);
            simulation.Order(tick => new ProduceUnitCommand(Me, tick, main.Id, "elves_builder"));
            Entity builder = WaitForUnit(simulation, "elves_builder", 200);
            Assert.Equal(target.Id, builder.Follow!.TargetId);
            simulation.RunUntil(() => !builder.HasMoveTarget && Edge(builder, target) <= StopDistance, 400, "stavitel dojde ke spojenci");

            Entity killer = world.Spawn(enemy, CombatWorld.Fighter, 40, 75);
            simulation.Run(1);
            simulation.Attack(enemy, target, killer);
            FixVec2 deathPlace = target.Position;
            while (world.IsAlive(target))
            {
                Assert.True(world.CurrentTick < 2000, "Cíl nezemřel.");
                deathPlace = target.Position;
                simulation.Run(1);
            }

            Assert.True(main.HasRallyPoint);
            Assert.False(main.RallyTargetId.IsValid, "Bod pořád ukazuje na mrtvou jednotku.");
            Assert.Equal(deathPlace, main.RallyPoint);

            simulation.Order(tick => new ProduceUnitCommand(Me, tick, main.Id, "elves_builder"));
            Entity second = WaitForUnit(simulation, "elves_builder", 200, except: builder);
            Assert.Null(second.Follow);
            Assert.True(second.HasMoveTarget);
            Assert.Equal(deathPlace, second.ArrivalCenter);
        }

        /// <summary>
        /// TEST DETERMINISMU: dvě simulace se stejným scénářem (skupina následuje
        /// pohybující se cíl, cíl zemře, následovníci pak bojují) mají 1 100 kroků
        /// v každém kroku stejný hash. Scénář opravdu prošel smrtí cíle.
        /// </summary>
        [Fact]
        public void Following_IsDeterministic()
        {
            Simulation first = CreateScript(out Script script);
            Simulation second = CreateScript(out _);
            for (int tick = 0; tick < 1100; tick++)
            {
                script.Step(first);
                script.Step(second);
                Assert.Equal(first.World.ComputeHash(), second.World.ComputeHash());
            }

            Assert.False(first.World.TryGetEntity(script.Target, out _), "Cíl nezemřel – test nic neověřuje.");
        }

        /// <summary>
        /// Uložení uprostřed následování pohybujícího se cíle: hash po načtení je stejný
        /// a obě simulace pak běží 500 kroků stejně (i přes smrt cíle).
        /// </summary>
        [Fact]
        public void Snapshot_WhileFollowingMovingTarget_RestoresIdentically()
        {
            Simulation original = CreateScript(out Script script);
            while (original.World.CurrentTick < 220)
            {
                script.Step(original);
            }

            Assert.Contains(original.World.Entities, e => e.Follow != null && e.HasMoveTarget);
            Assert.True(original.World.GetEntity(script.Target).HasMoveTarget, "Cíl stojí – test nic neověřuje.");
            AssertSameFuture(original, script, 500);
        }

        /// <summary>
        /// Uložení těsně po smrti cíle: v kroku smrti (následovníci ji ještě nezaznamenali –
        /// pamatují si místo smrti) i krok poté (jdou na místo smrti). Obě simulace pak
        /// běží 400 kroků stejně.
        /// </summary>
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void Snapshot_RightAfterTargetDeath_RestoresIdentically(int extraTicks)
        {
            Simulation original = CreateScript(out Script script);
            while (original.World.TryGetEntity(script.Target, out _))
            {
                Assert.True(original.World.CurrentTick < 1100, "Cíl nezemřel.");
                script.Step(original);
            }

            for (int i = 0; i < extraTicks; i++)
            {
                script.Step(original);
            }

            if (extraTicks == 0)
            {
                Assert.Contains(original.World.Entities, e => e.Follow != null);
            }
            else
            {
                Assert.Contains(original.World.Entities, e => e.OwnerId == Me && e.Follow == null && e.HasMoveTarget);
            }

            AssertSameFuture(original, script, 400);
        }

        /// <summary>Scénář pro determinismus a uložení (viz <see cref="Script"/>).</summary>
        private static Simulation CreateScript(out Script script)
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity target = world.Spawn(Me, CombatWorld.Dummy, 20, 60);
            var followers = new List<EntityId>();
            for (int i = 0; i < 4; i++)
            {
                followers.Add(world.Spawn(Me, CombatWorld.Fighter, 14 + (i % 2), 58 + (i / 2)).Id);
            }

            followers.Add(world.Spawn(Me, CombatWorld.Shooter, 14, 62).Id);
            followers.Add(world.Spawn(Me, "elves_builder", 13, 60).Id);
            world.Spawn(Foe, CombatWorld.Fighter, 70, 62);
            script = new Script(target.Id, followers.ToArray());
            return simulation;
        }

        /// <summary>
        /// Uloží a načte stav, ověří stejný hash a pak obě simulace krokuje
        /// <paramref name="ticks"/> kroků podle scénáře se stejným hashem v každém kroku.
        /// </summary>
        private static void AssertSameFuture(Simulation original, Script script, int ticks)
        {
            var loaded = new Simulation(CombatSnapshot.RoundTrip(original.World));
            Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());
            for (int tick = 0; tick < ticks; tick++)
            {
                script.Step(original);
                script.Step(loaded);
                Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());
            }
        }

        /// <summary>Vzdálenost dvou jednotek od okraje k okraji (jako v simulaci).</summary>
        private static Fix Edge(Entity a, Entity b)
        {
            return FixVec2.Distance(a.Position, b.Position) - a.CollisionRadius - b.CollisionRadius;
        }

        /// <summary>Žádné dvě jednotky se nepřekrývají víc než o <see cref="OverlapTolerance"/>.</summary>
        private static void AssertNoOverlap(IReadOnlyList<Entity> units)
        {
            for (int i = 0; i < units.Count; i++)
            {
                for (int j = i + 1; j < units.Count; j++)
                {
                    Fix gap = Edge(units[i], units[j]);
                    Assert.True(gap >= -OverlapTolerance, "Jednotky " + units[i].Id + " a " + units[j].Id + " se překrývají o " + (-gap) + ".");
                }
            }
        }

        /// <summary>Nastaví budově bod shromáždění na objekt (příkaz se musí přijmout).</summary>
        private static void SetRally(Simulation simulation, Building building, EntityId objectId)
        {
            Assert.True(SetRallyPointCommand.OnObject(Me, simulation.World.CurrentTick, building.Id, objectId).IsValid(simulation.World));
            simulation.Order(tick => SetRallyPointCommand.OnObject(Me, tick, building.Id, objectId));
        }

        /// <summary>Počká, až vznikne jednotka typu <paramref name="unitId"/> hráče <see cref="Me"/> (jiná než <paramref name="except"/>).</summary>
        private static Entity WaitForUnit(Simulation simulation, string unitId, int maxTicks, Entity? except = null)
        {
            Entity? unit = null;
            simulation.RunUntil(
                () =>
                {
                    unit = simulation.World.Entities.FirstOrDefault(e => e.OwnerId == Me && e.UnitType?.Id == unitId && e != except);
                    return unit != null;
                },
                maxTicks,
                "jednotka " + unitId + " vznikne");
            return unit!;
        }

        /// <summary>
        /// Scénář determinismu a uložení: krok 1 – šest jednotek (4 bojovníci, střelec,
        /// stavitel) začne následovat terč; krok 2 – terč jde na [45, 60]; krok 200 – terč
        /// jde na [66, 60] do dohledu nepřátelského bojovníka, který ho sám napadne a zabije.
        /// Následovníci pak dojdou na místo smrti a s nepřítelem bojují. Příkazy jsou
        /// svázané s číslem kroku, takže scénář jde spustit od libovolného (i načteného) stavu.
        /// </summary>
        private sealed class Script
        {
            private readonly EntityId[] followers;

            public Script(EntityId target, EntityId[] followers)
            {
                Target = target;
                this.followers = followers;
            }

            /// <summary>Následovaný terč.</summary>
            public EntityId Target { get; }

            /// <summary>Provede jeden krok simulace s příkazy scénáře pro tento krok.</summary>
            public void Step(Simulation simulation)
            {
                int tick = simulation.World.CurrentTick;
                var commands = new List<Command>();
                if (tick == 1)
                {
                    commands.Add(new FollowCommand(Me, tick, followers, Target));
                }
                else if (tick == 2)
                {
                    commands.Add(new MoveCommand(Me, tick, Target, new TileCoord(45, 60).Center));
                }
                else if (tick == 200)
                {
                    commands.Add(new MoveCommand(Me, tick, Target, new TileCoord(66, 60).Center));
                }

                simulation.Step(commands);
            }
        }
    }
}
