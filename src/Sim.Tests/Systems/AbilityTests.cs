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
    /// Schopnosti (úkol 5.2): Aura léčení, Vyhnutí, Magická střela a jejich kombinace,
    /// mana, cooldown, odmítnutí příkazu, determinismus a uložení hry. Schopnosti mají
    /// jen testovací jednotky (<see cref="CombatWorld"/>), skutečná data zatím žádné.
    /// </summary>
    public class AbilityTests
    {
        /// <summary>Hráč 0 (elfové) a hráč 1 (nemrtví) jsou nepřátelé.</summary>
        private const int Me = 0;

        private const int Foe = 1;

        /// <summary>Životy terčů s aurou a obyčejných terčů.</summary>
        private const int DummyHp = 500;

        /// <summary>Úder skleněného děla (50 normal) do těžkého brnění 4 terče: 50 × 100 % − 4.</summary>
        private const int GlassVsDummy = 46;

        /// <summary>Úder skleněného děla do lehkého brnění 0 (terče s vyhnutím, léčitel): 50.</summary>
        private const int GlassVsLight = 50;

        /// <summary>Magická střela (40 magic) do těžkého brnění 4: 40 × 125 % − 4.</summary>
        private const int MissileVsDummy = 46;

        /// <summary>Magická střela do lehkého brnění 0: 40 × 125 %.</summary>
        private const int MissileVsLight = 50;

        /// <summary>Mana mága při vzniku: 50 % ze 100 (rozhodnuto 12/2026).</summary>
        private const int MageStartMana = 50;

        /// <summary>Mana „chudého“ mága při vzniku: 50 % ze 30.</summary>
        private const int PoorMageStartMana = 15;

        /// <summary>Kroky, za které se mana mága (½ za krok) doplní z poloviny na maximum.</summary>
        private const int TicksToFillMageMana = 100;

        // ------------------------------------------------------------------
        // Aura léčení
        // ------------------------------------------------------------------

        /// <summary>
        /// Zraněná spřátelená jednotka v dosahu aury dostane přesně +1 HP každých 10 kroků
        /// (za 120 kroků přesně 12 léčení po 10 krocích) a léčení se zastaví na <c>max_hp</c>.
        /// Proč: zadání chce „1 HP za sekundu“ celočíselně – žádné zlomky životů ani
        /// dvojité léčení v jednom intervalu.
        /// </summary>
        [Fact]
        public void Aura_HealsWoundedAlly_OneHpEveryTenTicks_UpToMax()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            world.Spawn(Me, CombatWorld.Healer, 20, 20);
            Entity dummy = world.Spawn(Me, CombatWorld.Dummy, 23, 20);
            WoundByGlass(simulation, dummy);

            var healTicks = new List<int>();
            Fix previous = dummy.Hp();
            for (int tick = 0; tick < 120; tick++)
            {
                simulation.Run(1);
                if (dummy.Hp() != previous)
                {
                    Assert.Equal(Fix.One, dummy.Hp() - previous);
                    healTicks.Add(tick);
                    previous = dummy.Hp();
                }
            }

            Assert.Equal(12, healTicks.Count);
            for (int i = 1; i < healTicks.Count; i++)
            {
                Assert.Equal(10, healTicks[i] - healTicks[i - 1]);
            }

            Fix max = Fix.FromInt(DummyHp);
            simulation.RunUntil(() => dummy.Hp() == max, 600, "terč se doléčí");
            simulation.Run(50);
            Assert.Equal(max, dummy.Hp());
        }

        /// <summary>
        /// Jednotka mimo dosah aury a NEPŘÍTEL v dosahu nedostanou nic. Proč: aura je
        /// pro spřátelené jednotky – léčení nepřítele by byla chyba v rozlišení týmů.
        /// </summary>
        [Fact]
        public void Aura_DoesNotHeal_UnitsOutOfRange_OrEnemies()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            world.Spawn(Me, CombatWorld.Healer, 20, 20);
            Entity far = world.Spawn(Me, CombatWorld.Dummy, 30, 20);
            Entity enemy = world.Spawn(Foe, CombatWorld.Dummy, 22, 20);
            Entity mage = world.Spawn(Me, CombatWorld.Mage, 20, 24);

            WoundByGlass(simulation, far);
            simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, enemy);
            Assert.Equal(Fix.FromInt(DummyHp - MissileVsDummy), enemy.Hp());

            Fix farHp = far.Hp();
            Fix enemyHp = enemy.Hp();
            simulation.Run(100);
            Assert.Equal(farHp, far.Hp());
            Assert.Equal(enemyHp, enemy.Hp());
        }

        /// <summary>
        /// Dvě aury stejného druhu se nesčítají: jednotka v dosahu dvou léčitelů dostane
        /// za 100 kroků přesně +10 HP, ne +20. Proč: počítadlo léčení je na příjemci
        /// (jedno na druh aury), takže na počtu nositelů nezáleží.
        /// </summary>
        [Fact]
        public void Aura_TwoAurasOfSameKind_DoNotStack()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            world.Spawn(Me, CombatWorld.Healer, 20, 20);
            world.Spawn(Me, CombatWorld.Healer, 20, 22);
            Entity dummy = world.Spawn(Me, CombatWorld.Dummy, 22, 21);
            WoundByGlass(simulation, dummy);

            Fix before = dummy.Hp();
            simulation.Run(100);
            Assert.Equal(before + Fix.FromInt(10), dummy.Hp());
        }

        /// <summary>
        /// Aura přestane působit, když nositel ODEJDE z dosahu: po jeho odchodu terč
        /// 100 kroků nedostane nic.
        /// </summary>
        [Fact]
        public void Aura_Stops_WhenCarrierLeaves()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity healer = world.Spawn(Me, CombatWorld.Healer, 20, 20);
            Entity dummy = world.Spawn(Me, CombatWorld.Dummy, 23, 20);
            WoundByGlass(simulation, dummy);

            simulation.Order(tick => new MoveCommand(Me, tick, healer.Id, new TileCoord(60, 20).Center));
            simulation.RunUntil(() => FixVec2.Distance(healer.Position, dummy.Position) > Fix.FromInt(6), 200, "léčitel odejde z dosahu");

            Fix hp = dummy.Hp();
            simulation.Run(100);
            Assert.Equal(hp, dummy.Hp());
        }

        /// <summary>
        /// Aura přestane působit, když nositel ZEMŘE: tři nepřátelská skleněná děla
        /// léčitele zabijí a odejdou; terč pak 100 kroků nedostane nic.
        /// </summary>
        [Fact]
        public void Aura_Stops_WhenCarrierDies()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity healer = world.Spawn(Me, CombatWorld.Healer, 20, 20);
            Entity dummy = world.Spawn(Me, CombatWorld.Dummy, 23, 20);
            WoundByGlass(simulation, dummy);

            var killers = new List<Entity>();
            for (int i = 0; i < 3; i++)
            {
                killers.Add(world.Spawn(Foe, CombatWorld.Glass, 17, 19 + i));
            }

            simulation.Attack(Foe, healer, killers.ToArray());
            simulation.RunUntil(() => !world.IsAlive(healer), 200, "léčitel zemře");
            EntityId[] ids = killers.Select(k => k.Id).ToArray();
            simulation.Order(tick => new MoveCommand(Foe, tick, ids, new TileCoord(110, 110).Center));

            Fix hp = dummy.Hp();
            simulation.Run(100);
            Assert.True(world.IsAlive(dummy));
            Assert.Equal(hp, dummy.Hp());
        }

        // ------------------------------------------------------------------
        // Vyhnutí
        // ------------------------------------------------------------------

        /// <summary>
        /// Statistická kontrola: z 1 000+ útoků na jednotku s 20% vyhnutím mine 15–25 %.
        /// Druhá simulace se stejným seedem mine PŘESNĚ ve stejných krocích (hash shodný
        /// v každém kroku). Proč: náhoda musí být férová a zároveň deterministická –
        /// jinak by se klienti v multiplayeru rozešli při prvním hodu.
        /// </summary>
        [Fact]
        public void Evasion_MissesAboutTwentyPercent_AndIsDeterministic()
        {
            Simulation first = CreateEvasionRange(seed: 5, out Entity evader);
            Simulation second = CreateEvasionRange(seed: 5, out _);

            int misses = 0;
            int hits = 0;
            Fix previous = evader.Hp();
            int ticks = 0;
            while (misses + hits < 1000)
            {
                first.Run(1);
                second.Run(1);
                ticks++;
                Assert.True(ticks < 2000, "Příliš málo útoků – test je špatně postavený.");
                Assert.Equal(first.World.ComputeHash(), second.World.ComputeHash());

                int firstMisses = CountEvaded(first.World, Foe);
                Assert.Equal(firstMisses, CountEvaded(second.World, Foe));
                misses += firstMisses;

                int damage = (previous - evader.Hp()).ToIntTruncated();
                Assert.Equal(0, damage % GlassVsLight);
                hits += damage / GlassVsLight;
                previous = evader.Hp();
            }

            int percentTimesTen = misses * 1000 / (misses + hits);
            Assert.InRange(percentTimesTen, 150, 250);
        }

        /// <summary>
        /// Bez schopnosti Vyhnutí žádný útok nemine a simulace vůbec nehází kostkou
        /// (stav <see cref="SimRandom"/> se nezmění). Proč: jednotky bez schopnosti se
        /// mají chovat přesně jako v úkolu 5.1 a zbytečné hody by měnily průběh hry.
        /// </summary>
        [Fact]
        public void WithoutEvasion_NothingMisses_AndNoRandomIsUsed()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 40, 40);
            world.Spawn(Me, CombatWorld.Glass, 36, 40);
            world.Spawn(Me, CombatWorld.Glass, 44, 40);
            ulong randomBefore = world.Random.State;

            for (int tick = 0; tick < 50; tick++)
            {
                simulation.Run(1);
                Assert.Equal(0, CountEvaded(world, Foe));
            }

            Assert.Equal(Fix.FromInt(DummyHp - (10 * GlassVsDummy)), dummy.Hp());
            Assert.Equal(randomBefore, world.Random.State);
        }

        /// <summary>
        /// Magické střele se vyhnout nedá: 6 střel na jednotku s vyhnutím zasáhne všech
        /// 6 (každá přesně 50 HP) a nehází se (stav náhody beze změny).
        /// </summary>
        [Fact]
        public void MagicMissile_CannotBeEvaded()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity evader = world.Spawn(Foe, CombatWorld.Evader, 24, 20);
            Entity mage = world.Spawn(Me, CombatWorld.Mage, 20, 20);
            ulong randomBefore = world.Random.State;

            // Mág vzniká s polovinou many – na 6 střel si ji nejdřív doplní.
            simulation.Run(TicksToFillMageMana);
            for (int cast = 1; cast <= 6; cast++)
            {
                simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, evader);
                Assert.Equal(Fix.FromInt(CombatWorld.EvaderHp - (cast * MissileVsLight)), evader.Hp());
                Assert.Equal(0, CountEvaded(world, Foe));
                simulation.Run(CombatWorld.MissileCooldown - 1);
            }

            Assert.Equal(randomBefore, world.Random.State);
        }

        // ------------------------------------------------------------------
        // Magická střela
        // ------------------------------------------------------------------

        /// <summary>
        /// Seslání v dosahu: zásah ubere poškození podle tabulky (40 magic proti těžkému
        /// brnění 4 = 46), odečte se 30 many (50 + ½ doplnění v tomtéž kroku → 20,5),
        /// cooldown je 50, mág se nehne a hráč dostane hlášku o seslání.
        /// </summary>
        [Fact]
        public void MagicMissile_InRange_DealsTableDamage_SpendsMana_StartsCooldown()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity mage = world.Spawn(Me, CombatWorld.Mage, 20, 20);
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 24, 20);
            FixVec2 start = mage.Position;

            simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, dummy);

            Assert.Equal(Fix.FromInt(DummyHp - MissileVsDummy), dummy.Hp());
            Assert.Equal(Fix.FromInt(MageStartMana - CombatWorld.MissileManaCost) + Fix.Half, mage.Mana());
            Assert.Equal(CombatWorld.MissileCooldown, mage.Combatant!.AbilityCooldowns[0]);
            Assert.Equal(AttackMode.None, mage.Combatant.Mode);
            Assert.Equal(start, mage.Position);
            Assert.Contains(world.Notifications, n => n.Kind == NotificationKind.AbilityCast && n.Subject == mage.Id);
        }

        /// <summary>
        /// Střela je útok na dálku – smí i na letce (letec zblízka, 300 HP, lehké brnění:
        /// zásah za 50).
        /// </summary>
        [Fact]
        public void MagicMissile_CanTargetAir()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity mage = world.Spawn(Me, CombatWorld.Mage, 20, 20);
            Entity flyer = world.Spawn(Foe, CombatWorld.AirMelee, 24, 20);

            simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, flyer);
            Assert.Equal(Fix.FromInt(300 - MissileVsLight), flyer.Hp());
        }

        /// <summary>
        /// Příkaz v cooldownu se odmítne s hláškou a nic se neodečte; po uplynutí přesně
        /// 50 kroků (cooldown) jde seslat znovu – v kroku 49 ještě ne. Mana se mezitím
        /// doplnila o 50 × ½ = 25 (20,5 → 45,5 → po druhé střele 15,5). Proč: cooldown
        /// schopnosti musí trvat stejně dlouho jako cooldown útoku, i když se příkaz
        /// kontroluje před fází souboje (chyba o jeden krok).
        /// </summary>
        [Fact]
        public void MagicMissile_InCooldown_IsRejected_ThenReadyAfterCooldown()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity mage = world.Spawn(Me, CombatWorld.Mage, 20, 20);
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 24, 20);

            simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, dummy);
            simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, dummy);
            AssertRejected(simulation, "není připravená");
            Assert.Equal(Fix.FromInt(DummyHp - MissileVsDummy), dummy.Hp());
            Assert.Equal(Fix.FromInt(21), mage.Mana());

            simulation.Run(CombatWorld.MissileCooldown - 3);
            simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, dummy);
            AssertRejected(simulation, "není připravená");

            simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, dummy);
            Assert.Equal(0, simulation.LastRejectedCommandCount);
            Assert.Equal(Fix.FromInt(DummyHp - (2 * MissileVsDummy)), dummy.Hp());
            Assert.Equal(Fix.FromInt(15) + Fix.Half, mage.Mana());
        }

        /// <summary>
        /// Bez many se příkaz odmítne s hláškou a nic se nestane: „chudý“ mág (max 30,
        /// bez doplňování) vzniká s 15 manou a na střelu za 30 nikdy nedosáhne.
        /// </summary>
        [Fact]
        public void MagicMissile_WithoutMana_IsRejected()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity mage = world.Spawn(Me, CombatWorld.PoorMage, 20, 20);
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 24, 20);

            simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, dummy);
            AssertRejected(simulation, "Nedostatek many");
            Assert.Equal(Fix.FromInt(PoorMageStartMana), mage.Mana());
            Assert.Equal(0, mage.Combatant!.AbilityCooldowns[0]);
            Assert.Equal(Fix.FromInt(DummyHp), dummy.Hp());
        }

        /// <summary>
        /// Rozhodnutí 12/2026: jednotka vzniká s 50 % <c>max_mana</c> zaokrouhlenými DOLŮ
        /// na celé číslo (procento je v <c>combat.json</c>). Mág 100 → 50, „chudý“ mág
        /// 30 → 15, liché maximum 25 → 12, 1 → 0; jednotky bez magie 0. Proč: dělení
        /// musí být celočíselné a všude zaokrouhlovat stejně (determinismus).
        /// </summary>
        [Fact]
        public void NewUnit_StartsWithHalfMana_RoundedDown()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Rts.Sim.Data.CombatRules rules = world.Map.Combat;

            Assert.Equal(50, rules.StartingManaPercent);
            Assert.Equal(12, rules.StartingMana(25));
            Assert.Equal(0, rules.StartingMana(1));
            Assert.Equal(0, rules.StartingMana(0));
            Assert.Equal(Fix.FromInt(MageStartMana), world.Spawn(Me, CombatWorld.Mage, 20, 20).Mana());
            Assert.Equal(Fix.FromInt(PoorMageStartMana), world.Spawn(Me, CombatWorld.PoorMage, 22, 20).Mana());
            Assert.Equal(Fix.Zero, world.Spawn(Me, "elves_archer", 24, 20).Mana());
        }

        /// <summary>
        /// Na spojence (vlastní jednotku) a na nepřítele, kterého tým nevidí, se příkaz
        /// odmítne s hláškou a nic se neodečte (mana se jen doplní, cooldown 0). Proč: střela je
        /// útok; a odmítnutí neviděného cíle nic neprozradí – hráč na něj stejně kliknout nemůže.
        /// </summary>
        [Fact]
        public void MagicMissile_OnAlly_OrUnseenTarget_IsRejected()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity mage = world.Spawn(Me, CombatWorld.Mage, 20, 20);
            Entity ally = world.Spawn(Me, CombatWorld.Dummy, 22, 20);
            Entity hidden = world.Spawn(Foe, CombatWorld.Dummy, 100, 100);

            simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, ally);
            AssertRejected(simulation, "Neplatný cíl");
            simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, hidden);
            AssertRejected(simulation, "Neplatný cíl");

            // Za dva kroky se mana jen doplnila (+2 × ½) – nic se neodečetlo.
            Assert.Equal(Fix.FromInt(MageStartMana + 1), mage.Mana());
            Assert.Equal(0, mage.Combatant!.AbilityCooldowns[0]);
            Assert.Equal(Fix.FromInt(DummyHp), ally.Hp());
            Assert.Equal(Fix.FromInt(DummyHp), hidden.Hp());
        }

        /// <summary>Mana se po seslání doplňuje přesně o <c>mana_regen</c> (½) za krok až na <c>max_mana</c>.</summary>
        [Fact]
        public void Mana_RegeneratesByManaRegen_UpToMax()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity mage = world.Spawn(Me, CombatWorld.Mage, 20, 20);
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 24, 20);
            simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, dummy);

            Fix max = Fix.FromInt(CombatWorld.MageMaxMana);
            Fix previous = mage.Mana();
            for (int tick = 0; tick < 200; tick++)
            {
                simulation.Run(1);
                Assert.Equal(Fix.Min(max, previous + Fix.Half), mage.Mana());
                previous = mage.Mana();
            }

            Assert.Equal(max, mage.Mana());
        }

        /// <summary>
        /// Cíl mimo dosah (tým ho vidí díky jiné jednotce): mág k němu dojde a sešle,
        /// jakmile je v dosahu (od okraje k okraji), pak zastaví.
        /// </summary>
        [Fact]
        public void MagicMissile_OutOfRange_ApproachesAndCasts()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity mage = world.Spawn(Me, CombatWorld.Mage, 20, 20);
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 34, 20);
            world.Spawn(Me, CombatWorld.Dummy, 33, 23);

            simulation.UseAbility(Me, mage, CombatWorld.MagicMissile, dummy);
            Assert.Equal(Fix.FromInt(DummyHp), dummy.Hp());
            Assert.True(mage.HasMoveTarget, "Mág nevyrazil k cíli.");

            simulation.RunUntil(() => dummy.Hp() < Fix.FromInt(DummyHp), 300, "mág dojde a sešle");
            Assert.Equal(Fix.FromInt(DummyHp - MissileVsDummy), dummy.Hp());
            Fix edgeDistance = FixVec2.Distance(mage.Position, dummy.Position) - mage.CollisionRadius - dummy.CollisionRadius;
            Assert.True(edgeDistance <= Fix.FromInt(CombatWorld.MissileRange), "Mág seslal mimo dosah.");
            Assert.True(edgeDistance > Fix.FromInt(CombatWorld.MissileRange - 1), "Mág šel zbytečně blízko.");
            Assert.False(mage.HasMoveTarget);
            Assert.Equal(AttackMode.None, mage.Combatant!.Mode);
        }

        /// <summary>
        /// Cíl uteče do mlhy dřív, než k němu mág dojde: seslání se zruší s hláškou,
        /// mág zastaví a nic se neodečte (mana se jen doplňovala, cooldown 0) – platí se
        /// až při seslání.
        /// </summary>
        [Fact]
        public void MagicMissile_TargetLostInFog_CancelsWithoutCost()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            Entity mage = world.Spawn(Me, CombatWorld.Mage, 20, 20);
            Entity flyer = world.Spawn(Foe, CombatWorld.AirRanged, 34, 20);
            world.Spawn(Me, CombatWorld.Dummy, 33, 23);

            int tick = world.CurrentTick;
            simulation.Step(new List<Command>
            {
                new UseAbilityCommand(Me, tick, mage.Id, CombatWorld.MagicMissile, flyer.Id),
                new MoveCommand(Foe, tick, flyer.Id, new TileCoord(110, 120).Center),
            });

            simulation.RunUntil(() => mage.Combatant!.Mode == AttackMode.None, 400, "seslání se zruší");
            Assert.Contains(world.Notifications, n => n.Kind == NotificationKind.AbilityCancelled && n.Subject == mage.Id);
            simulation.Run(1);
            Assert.False(mage.HasMoveTarget);

            // Mana se celou dobu jen doplňovala (½ za krok od 50, nejvýš 100) – nic se neodečetlo.
            int elapsed = world.CurrentTick - tick;
            Fix expectedMana = Fix.Min(Fix.FromInt(CombatWorld.MageMaxMana), Fix.FromInt(MageStartMana) + Fix.FromFraction(elapsed, 2));
            Assert.Equal(expectedMana, mage.Mana());
            Assert.Equal(0, mage.Combatant!.AbilityCooldowns[0]);
            Assert.Equal(Fix.FromInt(300), flyer.Hp());
        }

        // ------------------------------------------------------------------
        // Kombinace
        // ------------------------------------------------------------------

        /// <summary>
        /// Aura léčí i jednotku, na kterou se útočí: během 100 kroků pod útokem
        /// skleněného děla terč dostal léčení a jeho životy přesně odpovídají
        /// „start − 46 × zásahy + léčení“. Proč: léčení a poškození jdou stejnou cestou
        /// a v jednom kroku se nepřebíjejí.
        /// </summary>
        [Fact]
        public void Aura_HealsUnitUnderAttack()
        {
            Simulation simulation = CombatWorld.Create();
            World world = simulation.World;
            world.Spawn(Me, CombatWorld.Healer, 20, 20);
            Entity dummy = world.Spawn(Me, CombatWorld.Dummy, 23, 20);
            world.Spawn(Foe, CombatWorld.Glass, 25, 20);

            (int hits, int heals) = TrackDamageAndHeals(simulation, dummy, GlassVsDummy, 100, out _);
            Assert.Equal(10, hits);
            Assert.Equal(10, heals);
            Assert.Equal(Fix.FromInt(DummyHp - (hits * GlassVsDummy) + heals), dummy.Hp());
        }

        /// <summary>
        /// Vyhnutí a aura na STEJNÉ jednotce fungují zároveň: 4 děla ji 300 kroků bijí
        /// (120 útoků) – část minula, zbytek zasáhl, a nositel se mezitím sám léčil
        /// (30 léčení). Životy přesně odpovídají zásahům a léčení.
        /// </summary>
        [Fact]
        public void EvasionAndAura_OnSameUnit_WorkTogether()
        {
            Simulation simulation = CombatWorld.Create(seed: 3);
            World world = simulation.World;
            Entity unit = world.Spawn(Me, CombatWorld.EvadingHealer, 40, 40);
            world.Spawn(Foe, CombatWorld.Glass, 36, 40);
            world.Spawn(Foe, CombatWorld.Glass, 44, 40);
            world.Spawn(Foe, CombatWorld.Glass, 40, 36);
            world.Spawn(Foe, CombatWorld.Glass, 40, 44);

            (int hits, int heals) = TrackDamageAndHeals(simulation, unit, GlassVsLight, 300, out int misses);
            Assert.Equal(120, hits + misses);
            Assert.True(misses > 0, "Žádný útok neminul.");
            Assert.True(hits > 0, "Žádný útok nezasáhl.");
            Assert.Equal(30, heals);
            Assert.Equal(Fix.FromInt(CombatWorld.EvaderHp - (hits * GlassVsLight) + heals), unit.Hp());
        }

        // ------------------------------------------------------------------
        // Determinismus a uložení
        // ------------------------------------------------------------------

        /// <summary>
        /// TEST DETERMINISMU SCHOPNOSTÍ: dvě simulace se stejným seedem a příkazy (aury,
        /// vyhnutí s hody náhody, magické střely v dosahu i s přiblížením) mají po 1 200
        /// krocích v každém kroku stejný hash. Schopnosti se musí opravdu použít.
        /// </summary>
        [Fact]
        public void AbilityBattle_IsDeterministic()
        {
            Simulation first = CreateAbilityBattle(out List<Command> orders, out _);
            Simulation second = CreateAbilityBattle(out _, out _);
            ulong randomBefore = first.World.Random.State;
            int casts = 0;

            for (int tick = 0; tick < 1200; tick++)
            {
                IReadOnlyList<Command> commands = tick == 0 ? orders : System.Array.Empty<Command>();
                first.Step(commands);
                second.Step(commands);
                Assert.Equal(first.World.ComputeHash(), second.World.ComputeHash());
                casts += first.World.Notifications.Count(n => n.Kind == NotificationKind.AbilityCast);
            }

            Assert.Equal(2, casts);
            Assert.NotEqual(randomBefore, first.World.Random.State);
        }

        /// <summary>
        /// Uložení hry během cooldownu, s rozpracovaným léčením aurou a s mágem na cestě
        /// k cíli (čekající seslání): hash po načtení je stejný a obě simulace pak běží
        /// 600 kroků naprosto stejně – včetně pozdějšího seslání a hodů na vyhnutí.
        /// </summary>
        [Fact]
        public void Snapshot_DuringCooldownAndPartialHealing_RestoresIdentically()
        {
            Simulation original = CreateAbilityBattle(out List<Command> orders, out AbilityBattle units);
            original.Step(orders);
            original.Run(24);

            Assert.True(units.Mage.Combatant!.AbilityCooldowns[0] > 0, "Mág nemá běžící cooldown.");
            Assert.Equal(AttackMode.Ability, units.FarMage.Combatant!.Mode);
            Assert.Contains(original.World.Entities, e => e.Combatant != null && e.Combatant.AuraProgress.Any(p => p > 0));
            Assert.True(units.Mage.Mana() < Fix.FromInt(CombatWorld.MageMaxMana));

            var loaded = new Simulation(CombatSnapshot.RoundTrip(original.World));
            Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());
            for (int tick = 0; tick < 600; tick++)
            {
                original.Step(System.Array.Empty<Command>());
                loaded.Step(System.Array.Empty<Command>());
                Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());
            }

            Assert.NotEqual(AttackMode.Ability, units.FarMage.Combatant!.Mode);
        }

        // ------------------------------------------------------------------
        // Pomůcky
        // ------------------------------------------------------------------

        /// <summary>Jednotky scény <see cref="CreateAbilityBattle"/>, na které se testy ptají.</summary>
        private sealed class AbilityBattle
        {
            public Entity Mage { get; init; } = null!;

            public Entity FarMage { get; init; } = null!;
        }

        /// <summary>
        /// Scéna se všemi schopnostmi: léčitelé a terče hráče 0 pod útokem tří
        /// skleněných děl (aura, poškození), mág hráče 0 sestřelí jedno dělo střelou
        /// (přiblíží se o kousek), druhý mág jde střelou na vzdálený terč, který tým
        /// vidí díky hlídce, a čtyři děla hráče 0 bijí nepřítele s vyhnutím (hody náhody).
        /// </summary>
        private static Simulation CreateAbilityBattle(out List<Command> orders, out AbilityBattle units)
        {
            Simulation simulation = CombatWorld.Create(11);
            World world = simulation.World;
            world.Spawn(Me, CombatWorld.Healer, 20, 20);
            world.Spawn(Me, CombatWorld.Dummy, 22, 20);
            world.Spawn(Me, CombatWorld.EvadingHealer, 21, 22);
            Entity glass = world.Spawn(Foe, CombatWorld.Glass, 25, 20);
            world.Spawn(Foe, CombatWorld.Glass, 25, 22);
            world.Spawn(Foe, CombatWorld.Glass, 25, 24);
            Entity mage = world.Spawn(Me, CombatWorld.Mage, 18, 24);

            world.Spawn(Foe, CombatWorld.Evader, 60, 40);
            world.Spawn(Me, CombatWorld.Glass, 56, 40);
            world.Spawn(Me, CombatWorld.Glass, 64, 40);
            world.Spawn(Me, CombatWorld.Glass, 60, 36);
            world.Spawn(Me, CombatWorld.Glass, 60, 44);

            Entity farMage = world.Spawn(Me, CombatWorld.Mage, 60, 90);
            Entity farTarget = world.Spawn(Foe, CombatWorld.Dummy, 80, 90);
            world.Spawn(Me, CombatWorld.Dummy, 79, 93);

            orders = new List<Command>
            {
                new UseAbilityCommand(Me, 0, mage.Id, CombatWorld.MagicMissile, glass.Id),
                new UseAbilityCommand(Me, 0, farMage.Id, CombatWorld.MagicMissile, farTarget.Id),
            };
            units = new AbilityBattle { Mage = mage, FarMage = farMage };
            return simulation;
        }

        /// <summary>
        /// Střelnice pro statistiku vyhnutí: nepřítel s vyhnutím (100 000 HP) a 18
        /// skleněných děl hráče 0 kolem něj v dostřelu – 18 útoků každých 10 kroků.
        /// </summary>
        private static Simulation CreateEvasionRange(ulong seed, out Entity evader)
        {
            Simulation simulation = CombatWorld.Create(seed);
            World world = simulation.World;
            evader = world.Spawn(Foe, CombatWorld.Evader, 40, 40);
            for (int x = 36; x <= 44; x++)
            {
                world.Spawn(Me, CombatWorld.Glass, x, 37);
                world.Spawn(Me, CombatWorld.Glass, x, 43);
            }

            return simulation;
        }

        /// <summary>
        /// Zraní jednotku <paramref name="victim"/> jedním úderem nepřátelského skleněného
        /// děla, které hned zastřelí vlastní elfí střelec (oba udeří v tomtéž kroku –
        /// současnost útoků). Testy tak nepotřebují přístup k vnitřnímu stavu životů.
        /// Dělo stojí 2 dlaždice vpravo, střelec 8 dlaždic vpravo od oběti.
        /// </summary>
        private static void WoundByGlass(Simulation simulation, Entity victim)
        {
            World world = simulation.World;
            TileCoord tile = TileCoord.FromPosition(victim.Position);
            Entity glass = world.Spawn(Foe, CombatWorld.Glass, tile.X + 2, tile.Y);
            world.Spawn(victim.OwnerId, "elves_archer", tile.X + 8, tile.Y);
            Fix before = victim.Hp();

            simulation.Run(1);
            Assert.False(world.IsAlive(glass), "Střelec dělo nezastřelil.");
            Assert.True(victim.Hp() < before, "Dělo oběť nezranilo.");
        }

        /// <summary>
        /// Krokuje <paramref name="ticks"/> kroků a rozloží změnu životů jednotky v každém
        /// kroku na zásahy (po <paramref name="damagePerHit"/>) a léčení aurou (+1).
        /// Změna v kroku = −zásahy × poškození + léčení (0 nebo 1), takže
        /// léčení = změna mod poškození (nezáporně) a zásahy = (léčení − změna) / poškození.
        /// </summary>
        private static (int Hits, int Heals) TrackDamageAndHeals(Simulation simulation, Entity unit, int damagePerHit, int ticks, out int misses)
        {
            int hits = 0;
            int heals = 0;
            misses = 0;
            int previous = unit.Hp().ToIntTruncated();
            for (int tick = 0; tick < ticks; tick++)
            {
                simulation.Run(1);
                int now = unit.Hp().ToIntTruncated();
                int delta = now - previous;
                int heal = ((delta % damagePerHit) + damagePerHit) % damagePerHit;
                Assert.InRange(heal, 0, 1);
                heals += heal;
                hits += (heal - delta) / damagePerHit;
                misses += CountEvaded(simulation.World, unit.OwnerId);
                previous = now;
            }

            return (hits, heals);
        }

        /// <summary>Počet hlášek „útok minul“ pro hráče <paramref name="player"/> v posledním kroku.</summary>
        private static int CountEvaded(World world, int player)
        {
            return world.Notifications.Count(n => n.Kind == NotificationKind.AttackEvaded && n.PlayerId == player);
        }

        /// <summary>Poslední krok odmítl právě jeden příkaz a hráč 0 dostal hlášku s textem <paramref name="reason"/>.</summary>
        private static void AssertRejected(Simulation simulation, string reason)
        {
            Assert.Equal(1, simulation.LastRejectedCommandCount);
            Assert.Contains(simulation.World.Notifications, n => n.Kind == NotificationKind.CommandRejected && n.PlayerId == Me && n.Message.Contains(reason));
        }
    }
}
