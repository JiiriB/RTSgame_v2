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
    /// Souboj (úkol 5.1): útok na dálku a zblízka, cooldown, poškození podle tabulky,
    /// smrt, současnost útoků, regenerace, automatické vyhledání cíle s limitem
    /// pronásledování a návratem, stavitelé a pohyb bez útoku, ztráta cíle v mlze.
    /// </summary>
    public class CombatTests
    {
        /// <summary>Hráč 0 (elfové) a hráč 1 (nemrtví) jsou nepřátelé.</summary>
        private const int Me = 0;

        private const int Foe = 1;

        /// <summary>
        /// Střelec na dálku: cíl v dostřelu bije, aniž by se pohnul; každý úder ubere
        /// přesně poškození z tabulky (elfí střelec 18 pierce proti těžkému brnění 4:
        /// 18 × 50 % − 4 = 5) a údery jdou přesně po <c>attack_cooldown</c> (18) krocích.
        /// Proč: cooldown a vzorec poškození jsou základ vyváženosti – chyba o jeden
        /// krok by změnila sílu všech jednotek.
        /// </summary>
        [Fact]
        public void Ranged_StrikesEveryCooldown_WithTableDamage_WithoutMoving()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity archer = world.Spawn(Me, "elves_archer", 20, 20);
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 25, 20);
            FixVec2 start = archer.Position;

            var hitTicks = new List<int>();
            Fix previous = dummy.Hp();
            for (int tick = 0; tick < 120; tick++)
            {
                simulation.Run(1);
                if (dummy.Hp() != previous)
                {
                    Assert.Equal(Fix.FromInt(5), previous - dummy.Hp());
                    hitTicks.Add(tick);
                    previous = dummy.Hp();
                }

                Assert.Equal(start, archer.Position);
            }

            Assert.True(hitTicks.Count >= 6, "Střelec udeřil jen " + hitTicks.Count + "×.");
            for (int i = 1; i < hitTicks.Count; i++)
            {
                Assert.Equal(18, hitTicks[i] - hitTicks[i - 1]);
            }
        }

        /// <summary>
        /// Útok zblízka na příkaz: bojovník dojde k cíli, z dostřelu 1 (od okraje
        /// k okraji) ho ubíjí po 18 (22 normal − brnění 4) a cíl zemře – zmizí ze světa.
        /// Útočník pak nemá cíl ani rozkaz k pohybu.
        /// </summary>
        [Fact]
        public void Melee_OnCommand_ApproachesAndKills_ThenStandsIdle()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity warrior = world.Spawn(Me, "elves_warrior", 20, 20);
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 28, 20);
            simulation.Run(1);
            simulation.Attack(Me, dummy, warrior);

            Fix previous = dummy.Hp();
            int hits = 0;
            simulation.RunUntil(() =>
            {
                if (world.IsAlive(dummy) && dummy.Hp() != previous)
                {
                    Assert.Equal(Fix.FromInt(18), previous - dummy.Hp());
                    Fix gap = FixVec2.Distance(warrior.Position, dummy.Position) - warrior.CollisionRadius - dummy.CollisionRadius;
                    Assert.True(gap <= Fix.One, "Bojovník udeřil z " + gap + " dlaždice (dostřel 1).");
                    previous = dummy.Hp();
                    hits++;
                }

                return !world.IsAlive(dummy);
            }, 800, "terč zemře");

            // ⌈500 / 18⌉ = 28 úderů; smrtelný úder test nevidí (jednotka v tomtéž kroku zmizí).
            Assert.Equal(27, hits);
            Assert.False(world.TryGetEntity(dummy.Id, out _));
            simulation.Run(1);
            Assert.False(warrior.Combatant!.HasTarget);
            Assert.False(warrior.HasMoveTarget);
        }

        /// <summary>
        /// Současnost útoků: dvě „skleněná děla“ (10 životů, rána 50) se navzájem
        /// zasáhnou ve stejném kroku – zemřou OBĚ. Proč: kdyby se mrtvé jednotky
        /// mazaly hned, vždy by přežila ta s nižším ID (dřív na řadě) – nespravedlivé
        /// a v multiplayeru zneužitelné.
        /// </summary>
        [Fact]
        public void MutualKill_InTheSameTick_BothDie()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity a = world.Spawn(Me, CombatWorld.Glass, 20, 20);
            Entity b = world.Spawn(Foe, CombatWorld.Glass, 23, 20);

            simulation.RunUntil(() => !world.IsAlive(a) || !world.IsAlive(b), 20, "někdo zemře");
            Assert.False(world.IsAlive(a));
            Assert.False(world.IsAlive(b));
        }

        /// <summary>
        /// Regenerace: zraněná jednotka přidává každý krok přesně <c>hp_regen</c>
        /// (elfí bojovník 1/10) a nikdy nepřekročí <c>max_hp</c>.
        /// </summary>
        [Fact]
        public void Regeneration_AddsHpRegenEachTick_UpToMax()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity warrior = world.Spawn(Me, "elves_warrior", 20, 20);
            Entity glass = world.Spawn(Foe, CombatWorld.Glass, 24, 20);
            simulation.RunUntil(() => !world.IsAlive(glass), 100, "bojovník zabije skleněné dělo");

            Fix max = Fix.FromInt(650);
            Fix regen = Fix.FromFraction(1, 10);
            Assert.True(warrior.Hp() < max, "Bojovník nebyl zraněn – test nic neověřuje.");
            Fix previous = warrior.Hp();
            simulation.RunUntil(() =>
            {
                Assert.True(warrior.Hp() <= max);
                Assert.Equal(Fix.Min(max, previous + regen), warrior.Hp());
                previous = warrior.Hp();
                return warrior.Hp() == max;
            }, 2000, "plné životy");
        }

        /// <summary>
        /// Automatický útok: stojící bojovník sám napadne nepřítele v dohledu, zabije
        /// ho a vrátí se na hlídané místo (místo, kde stál). Proč: hráč nemusí
        /// hlídat každou jednotku – a jednotka mu po boji neutíká z pozice.
        /// </summary>
        [Fact]
        public void AutoAttack_KillsEnemyInSight_AndReturnsToGuard()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity warrior = world.Spawn(Me, "elves_warrior", 40, 40);
            FixVec2 guard = warrior.Position;
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 46, 40);

            simulation.RunUntil(() => !world.IsAlive(dummy), 800, "terč zemře");
            Assert.True(FixVec2.Distance(warrior.Position, guard) > Fix.FromInt(3), "Bojovník k terči vůbec nešel.");
            simulation.RunUntil(() => !warrior.HasMoveTarget && FixVec2.Distance(warrior.Position, guard) <= Fix.Half, 300, "návrat na hlídané místo");
            simulation.Run(1);
            Assert.False(warrior.Combatant!.HasTarget);
            Assert.False(warrior.Combatant.HasGuard);
        }

        /// <summary>
        /// Limit pronásledování (PROVIZORNÍ 8 dlaždic): nepřítel, který utíká, se
        /// pronásleduje jen do limitu od hlídaného místa, pak se jednotka vrátí.
        /// Proč: jinak by jeden nepřítel odlákal obranu základny přes celou mapu.
        /// </summary>
        [Fact]
        public void AutoAttack_StopsChasingBeyondLeash_AndReturns()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity warrior = world.Spawn(Me, "elves_warrior", 40, 40);
            FixVec2 guard = warrior.Position;
            Entity runner = world.Spawn(Foe, "undead_builder", 45, 40);
            simulation.Run(1);
            simulation.Order(tick => new MoveCommand(Foe, tick, runner.Id, new TileCoord(110, 40).Center));

            Fix leash = CombatWorld.Data.Combat.AutoChaseDistance;
            bool chased = false;
            for (int tick = 0; tick < 600; tick++)
            {
                simulation.Run(1);
                chased |= warrior.Combatant!.HasTarget;
                Assert.True(FixVec2.Distance(warrior.Position, guard) <= leash + Fix.FromInt(2), $"Krok {tick}: bojovník je {FixVec2.Distance(warrior.Position, guard)} od hlídaného místa.");
            }

            Assert.True(chased, "Bojovník utíkajícího nepřítele vůbec nenapadl.");
            Assert.True(world.IsAlive(runner));
            Assert.False(warrior.Combatant!.HasTarget);
            Assert.True(FixVec2.Distance(warrior.Position, guard) <= Fix.Half, "Bojovník se nevrátil na hlídané místo.");
        }

        /// <summary>
        /// Stavitelé útočí jen na příkaz (rozhodnuto 12/2026): stavitel vedle nepřítele
        /// sám neútočí, po <see cref="AttackCommand"/> ano – po 2 (6 normal − brnění 4).
        /// Proč: těžba se nemá přerušovat kvůli nepříteli, který jde kolem.
        /// </summary>
        [Fact]
        public void Builder_DoesNotAutoAttack_ButAttacksOnCommand()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity builder = world.Spawn(Me, "elves_builder", 20, 20);
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 21, 20);

            simulation.Run(60);
            Assert.Equal(Fix.FromInt(500), dummy.Hp());

            simulation.Attack(Me, dummy, builder);
            Fix previous = dummy.Hp();
            for (int tick = 0; tick < 40; tick++)
            {
                simulation.Run(1);
                if (dummy.Hp() != previous)
                {
                    Assert.Equal(Fix.FromInt(2), previous - dummy.Hp());
                    previous = dummy.Hp();
                }
            }

            Assert.True(dummy.Hp() < Fix.FromInt(500), "Stavitel na příkaz neútočil.");
        }

        /// <summary>
        /// Pravidlo 4.5a: <see cref="MoveCommand"/> nikdy neútočí – bojovník projde
        /// těsně kolem nepřítele a nechá ho být. Po příchodu (daleko za dohledem) stojí.
        /// </summary>
        [Fact]
        public void MoveCommand_NeverAttacks()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity warrior = world.Spawn(Me, "elves_warrior", 10, 60);
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 30, 62);
            simulation.Order(tick => new MoveCommand(Me, tick, warrior.Id, new TileCoord(100, 60).Center));

            bool passedClose = false;
            simulation.RunUntil(() =>
            {
                Assert.Equal(Fix.FromInt(500), dummy.Hp());
                passedClose |= FixVec2.Distance(warrior.Position, dummy.Position) < Fix.FromInt(3);
                return !warrior.HasMoveTarget;
            }, 800, "příchod");

            Assert.True(passedClose, "Bojovník neprošel kolem nepřítele – test nic neověřuje.");
            simulation.Run(50);
            Assert.Equal(Fix.FromInt(500), dummy.Hp());
        }

        /// <summary>
        /// Pravidlo „Cíle útoku“ i u automatického útoku: pozemní bojovník zblízka
        /// si letce za cíl nevybere, pozemní střelec vedle něj ano. (Letec zblízka
        /// sám útočí jen na letce, takže na pozemní jednotky neútočí.)
        /// </summary>
        [Fact]
        public void AutoAttack_GroundMeleeIgnoresAir_GroundRangedShootsAir()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity warrior = world.Spawn(Me, "elves_warrior", 20, 20);
            Entity archer = world.Spawn(Me, "elves_archer", 18, 20);
            Entity flyer = world.Spawn(Foe, CombatWorld.AirMelee, 21, 21);

            for (int tick = 0; tick < 50; tick++)
            {
                simulation.Run(1);
                Assert.NotEqual(flyer.Id, warrior.Combatant!.TargetId);
            }

            Assert.True(flyer.Hp() < Fix.FromInt(300), "Střelec na letce nestřílel.");
            Assert.Equal(Fix.FromInt(650), warrior.Hp());
            Assert.Equal(Fix.FromInt(420), archer.Hp());
        }

        /// <summary>
        /// <see cref="AttackCommand"/> ověřuje pravidlo „Cíle útoku“ pro všechny čtyři
        /// řádky tabulky (pozemní/letecký útočník × zblízka/na dálku) proti pozemnímu
        /// i leteckému cíli. Neplatný cíl = příkaz odmítnut.
        /// </summary>
        [Theory]
        [InlineData("elves_warrior", true, false)]
        [InlineData("elves_archer", true, true)]
        [InlineData(CombatWorld.AirMelee, false, true)]
        [InlineData(CombatWorld.AirRanged, true, true)]
        public void AttackCommand_FollowsTargetTable(string attackerId, bool ground, bool air)
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity attacker = world.Spawn(Me, attackerId, 20, 20);
            Entity groundTarget = world.Spawn(Foe, CombatWorld.Dummy, 23, 22);
            Entity airTarget = world.Spawn(Foe, CombatWorld.AirMelee, 23, 18);
            simulation.Run(1);

            int tick = world.CurrentTick;
            Assert.Equal(ground, new AttackCommand(Me, tick, attacker.Id, groundTarget.Id).IsValid(world));
            Assert.Equal(air, new AttackCommand(Me, tick, attacker.Id, airTarget.Id).IsValid(world));
        }

        /// <summary>
        /// Výjimky z dat platí i v příkazu: pozemní jednotka zblízka s <c>can_target_air</c>
        /// smí na letce, střelec s <c>can_target_ground: false</c> nesmí na pozemní cíl.
        /// </summary>
        [Fact]
        public void AttackCommand_RespectsDataOverrides()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity antiAir = world.Spawn(Me, CombatWorld.AntiAirMelee, 20, 20);
            Entity noGround = world.Spawn(Me, CombatWorld.NoGroundRanged, 20, 21);
            Entity groundTarget = world.Spawn(Foe, CombatWorld.Dummy, 23, 22);
            Entity airTarget = world.Spawn(Foe, CombatWorld.AirMelee, 23, 18);
            simulation.Run(1);

            int tick = world.CurrentTick;
            Assert.True(new AttackCommand(Me, tick, antiAir.Id, airTarget.Id).IsValid(world));
            Assert.False(new AttackCommand(Me, tick, noGround.Id, groundTarget.Id).IsValid(world));
            Assert.True(new AttackCommand(Me, tick, noGround.Id, airTarget.Id).IsValid(world));
        }

        /// <summary>
        /// Odmítnutí příkazu: vlastní jednotka, spojenec, nepřítel mimo dohled týmu
        /// (odmítnutí nic neprozradí – hráč na neviditelnou jednotku kliknout nemůže),
        /// cizí útočník. Smíšený výběr: kdo na cíl nesmí (bojovník na letce), dělá
        /// dál, co dělal; střelec z téhož výběru útočí.
        /// </summary>
        [Fact]
        public void AttackCommand_RejectsInvalidTargets_AndSkipsUnitsThatCannotAttack()
        {
            Simulation simulation = CombatWorld.Create(1, 0, 0, 1);
            World world = simulation.World;
            Entity warrior = world.Spawn(Me, "elves_warrior", 20, 20);
            Entity archer = world.Spawn(Me, "elves_archer", 20, 21);
            Entity own = world.Spawn(Me, CombatWorld.Dummy, 22, 20);
            Entity ally = world.Spawn(1, CombatWorld.Dummy, 22, 21);
            Entity flyer = world.Spawn(2, CombatWorld.AirRanged, 24, 24);
            Entity hidden = world.Spawn(2, CombatWorld.Dummy, 100, 100);
            simulation.Run(1);

            int tick = world.CurrentTick;
            Assert.False(new AttackCommand(Me, tick, warrior.Id, own.Id).IsValid(world));
            Assert.False(new AttackCommand(Me, tick, warrior.Id, ally.Id).IsValid(world));
            Assert.False(new AttackCommand(Me, tick, archer.Id, hidden.Id).IsValid(world));
            Assert.False(new AttackCommand(2, tick, warrior.Id, own.Id).IsValid(world));
            Assert.False(new AttackCommand(Me, tick, warrior.Id, flyer.Id).IsValid(world));

            simulation.Order(t => new AttackCommand(Me, t, new[] { warrior.Id, archer.Id }, flyer.Id));
            Assert.Equal(flyer.Id, archer.Combatant!.TargetId);
            Assert.NotEqual(flyer.Id, warrior.Combatant!.TargetId);
        }

        /// <summary>
        /// Cíl na příkaz zmizí v mlze: útočník nepronásleduje naslepo, dojde na místo,
        /// kde ho tým viděl naposledy, a zastaví (PROVIZORNÍ). Proč: znalost týmu –
        /// jednotky nevědí, kam nepřítel v mlze utekl.
        /// </summary>
        [Fact]
        public void CommandedTarget_LostInFog_UnitGoesToLastSeenPlaceAndStops()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity archer = world.Spawn(Me, "elves_archer", 20, 60);
            Entity flyer = world.Spawn(Foe, CombatWorld.AirRanged, 26, 60);
            simulation.Run(1);
            simulation.Attack(Me, flyer, archer);
            simulation.Order(tick => new MoveCommand(Foe, tick, flyer.Id, new TileCoord(120, 60).Center));

            simulation.RunUntil(() => !archer.Combatant!.HasTarget, 400, "střelec ztratí cíl");
            simulation.RunUntil(() => !archer.HasMoveTarget, 400, "střelec zastaví");
            Assert.True(world.IsAlive(flyer));
            Assert.True(FixVec2.Distance(archer.Position, flyer.Position) > archer.SightRange, "Střelec cíl neztratil z dohledu.");
            Assert.True(archer.Position.X > Fix.FromInt(26), "Střelec za cílem vůbec nešel.");
        }

        /// <summary>
        /// Útok na budovu na příkaz: bojovníci zničí nepřátelská kasárna (budova zmizí,
        /// uvolní dlaždice, vlastník dostane hlášku). Byla to poslední budova hráče 1 –
        /// prohrál, jeho jednotky (i daleký stavitel) zmizely a zápas skončil vítězstvím
        /// týmu 0 (každý hráč dostal hlášku o výsledku).
        /// </summary>
        [Fact]
        public void DestroyingLastBuilding_DefeatsPlayer_AndEndsMatch()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            world.Place(Me, "elves_main_building", 4, 4);
            Building barracks = world.Place(Foe, "undead_barracks", 50, 40);
            Entity farBuilder = world.Spawn(Foe, "undead_builder", 110, 110);
            var warriors = new List<Entity>();
            for (int i = 0; i < 12; i++)
            {
                warriors.Add(world.Spawn(Me, "elves_warrior", 44 + (i % 3), 38 + (i / 3)));
            }

            simulation.Run(1);
            simulation.Attack(Me, barracks.Id, warriors.ToArray());

            List<PlayerNotification> notices = new List<PlayerNotification>();
            simulation.RunUntil(() =>
            {
                notices.AddRange(world.Notifications);
                return !world.TryGetBuilding(barracks.Id, out _);
            }, 2000, "kasárna zničena");

            Assert.Contains(notices, n => n.PlayerId == Foe && n.Kind == NotificationKind.BuildingDestroyed);
            Assert.True(world.IsAreaFree(barracks.Origin, barracks.Width, barracks.Height));
            Assert.True(world.IsDefeated(Foe));
            Assert.False(world.IsDefeated(Me));
            Assert.False(world.IsAlive(farBuilder));
            Assert.DoesNotContain(world.Entities, e => e.OwnerId == Foe);
            Assert.True(world.IsMatchOver);
            Assert.Equal(0, world.WinningTeam);
            Assert.Contains(notices, n => n.PlayerId == Me && n.Kind == NotificationKind.MatchWon);
            Assert.Contains(notices, n => n.PlayerId == Foe && n.Kind == NotificationKind.MatchLost);
            Assert.Contains(notices, n => n.PlayerId == Me && n.Kind == NotificationKind.PlayerDefeated);
        }

        /// <summary>
        /// Po smrti nezůstane nic „viset“: oba útočníci (i ten, který neudeřil poslední
        /// ránu) mrtvý cíl pustí, simulace běží dál bez chyby a stav jde uložit a načíst.
        /// Proč: cíl je jen ID – na mrtvou jednotku nesmí zůstat platný odkaz.
        /// </summary>
        [Fact]
        public void DeadUnit_LeavesNoDanglingReferences()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity a = world.Spawn(Me, "elves_warrior", 30, 30);
            Entity b = world.Spawn(Me, "elves_warrior", 31, 30);
            Entity victim = world.Spawn(Foe, CombatWorld.Glass, 33, 30);
            simulation.RunUntil(() => !world.IsAlive(victim), 100, "oběť zemře");

            simulation.Run(2);
            Assert.All(new[] { a, b }, unit => Assert.NotEqual(victim.Id, unit.Combatant!.TargetId));
            Assert.Equal(world.ComputeHash(), CombatSnapshot.RoundTrip(world).ComputeHash());
        }
    }
}
