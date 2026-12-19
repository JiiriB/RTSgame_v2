using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Combat;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Bod shromáždění na objektu (úkol 5.4, <see cref="SetRallyPointCommand.OnObject"/>):
    /// na nepřátelské budově / jednotce nová bojová jednotka útočí (útok za pohybu
    /// s cílem bodu, cíl má přednost), po zničení cíle se bod změní na bod na zemi,
    /// na vlastní budově jednotka jen stojí u ní, stavitel neútočí, cíl v mlze →
    /// poslední známé místo, neznámý objekt se odmítne; determinismus a uložení.
    /// </summary>
    public class RallyObjectTests
    {
        /// <summary>Hráč 0 (elfové) a hráč 1 (nemrtví) jsou nepřátelé.</summary>
        private const int Me = 0;

        private const int Foe = 1;

        /// <summary>Řada, ve které stojí budovy scén.</summary>
        private const int Row = 60;

        /// <summary>Kroky výroby testovací jednotky (build_time 100) + rezerva.</summary>
        private const int ProductionTicks = 110;

        /// <summary>
        /// HLAVNÍ TEST: bod na nepřátelské budově. Nový bojovník zblízka k ní dojde
        /// a napadne ji (útok za pohybu s cílem bodu).
        /// </summary>
        [Fact]
        public void EnemyBuilding_NewFighterWalksThereAndAttacksIt()
        {
            Simulation simulation = CreateScene(out Building barracks, out Building enemy);
            World world = simulation.World;
            SetRally(simulation, barracks, enemy.Id);
            Assert.Equal(enemy.Id, barracks.RallyTargetId);

            simulation.Order(tick => new ProduceUnitCommand(Me, tick, barracks.Id, CombatWorld.Fighter));
            Entity fighter = WaitForUnit(simulation, CombatWorld.Fighter);
            Assert.True(fighter.Combatant!.HasAttackMove);
            Assert.Equal(enemy.Id, fighter.Combatant.AttackMoveObjective);

            simulation.RunUntil(() => enemy.DamageTaken > 0, 400, "bojovník napadne nepřátelskou budovu");
            Assert.Equal(enemy.Id, fighter.Combatant.TargetId);
            Assert.Equal(AttackMode.AttackMove, fighter.Combatant.Mode);
        }

        /// <summary>
        /// Střelec s bodem na nepřátelské budově ji napadne Z DOSTŘELU (6 dlaždic):
        /// při prvním zásahu je od budovy dál než na dosah ruky.
        /// </summary>
        [Fact]
        public void EnemyBuilding_ShooterAttacksFromRange()
        {
            Simulation simulation = CreateScene(out Building barracks, out Building enemy);
            SetRally(simulation, barracks, enemy.Id);
            simulation.Order(tick => new ProduceUnitCommand(Me, tick, barracks.Id, CombatWorld.Shooter));
            Entity shooter = WaitForUnit(simulation, CombatWorld.Shooter);

            simulation.RunUntil(() => enemy.DamageTaken > 0, 400, "střelec napadne nepřátelskou budovu");
            long edge = CombatGeometry.DistanceSquaredToRectRaw(shooter.Position, enemy.Origin, enemy.Width, enemy.Height);
            Fix three = Fix.FromInt(3);
            Assert.True(edge > three.Raw * three.Raw, "Střelec došel až k budově – nestřílel z dostřelu.");
        }

        /// <summary>
        /// Po zničení cíle se z bodu stane bod na zemi v místě cíle: budova si ID
        /// zapomene a bod zůstane ve středu zničené budovy.
        /// </summary>
        [Fact]
        public void TargetDestroyed_RallyBecomesGroundPoint()
        {
            Simulation simulation = CreateScene(out Building barracks, out Building enemy);
            World world = simulation.World;
            FixVec2 center = CombatGeometry.RectCenter(enemy.Origin, enemy.Width, enemy.Height);
            SetRally(simulation, barracks, enemy.Id);
            simulation.Order(tick => new ProduceUnitCommand(Me, tick, barracks.Id, CombatWorld.Fighter));

            simulation.RunUntil(() => !world.TryGetBuilding(enemy.Id, out _), 1500, "bojovník zničí nepřátelskou budovu");
            simulation.Run(1);

            Assert.True(barracks.HasRallyPoint);
            Assert.False(barracks.RallyTargetId.IsValid, "Bod pořád ukazuje na zničenou budovu.");
            Assert.Equal(center, barracks.RallyPoint);
        }

        /// <summary>
        /// Cíl bodu má přednost (rozhodnuto 12/2026): bojovník jde na nepřátelskou
        /// budovu, i když má blíž nepřátelský terč – na terč nikdy neútočí.
        /// </summary>
        [Fact]
        public void Objective_HasPriorityOverOtherEnemies()
        {
            Simulation simulation = CreateScene(out Building barracks, out Building enemy);
            World world = simulation.World;
            Entity dummy = world.Spawn(Foe, CombatWorld.Dummy, 26, Row + 3);
            SetRally(simulation, barracks, enemy.Id);
            simulation.Order(tick => new ProduceUnitCommand(Me, tick, barracks.Id, CombatWorld.Fighter));
            Entity fighter = WaitForUnit(simulation, CombatWorld.Fighter);

            simulation.RunUntil(() =>
            {
                Assert.NotEqual(dummy.Id, fighter.Combatant!.TargetId);
                return enemy.DamageTaken > 0;
            }, 400, "bojovník napadne budovu");
            Assert.Equal(Fix.FromInt(500), dummy.Hp());
        }

        /// <summary>
        /// Bod na nepřátelské létající jednotce: střelec na ni útočí, bojovník zblízka
        /// (na letce nesmí) jen dojde k ní a zůstane stát.
        /// </summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void EnemyFlyer_ShooterAttacks_FighterOnlyWalks(bool shooter)
        {
            Simulation simulation = CreateScene(out Building barracks, out _, enemyBuilding: false);
            World world = simulation.World;
            Entity flyer = world.Spawn(Foe, CombatWorld.AirMelee, 28, Row + 1);
            simulation.Run(1);
            SetRally(simulation, barracks, flyer.Id);
            Assert.Equal(flyer.Id, barracks.RallyTargetId);

            string type = shooter ? CombatWorld.Shooter : CombatWorld.Fighter;
            simulation.Order(tick => new ProduceUnitCommand(Me, tick, barracks.Id, type));
            Entity unit = WaitForUnit(simulation, type);

            if (shooter)
            {
                simulation.RunUntil(() => flyer.Hp() < Fix.FromInt(300), 300, "střelec napadne letce");
                return;
            }

            simulation.RunUntil(() =>
            {
                Assert.Equal(AttackMode.None, unit.Combatant!.Mode);
                return !unit.HasMoveTarget;
            }, 400, "bojovník dojde k letci");
            Assert.Equal(Fix.FromInt(300), flyer.Hp());
            Assert.True(FixVec2.Distance(unit.Position, flyer.Position) <= Fix.FromInt(3), "Bojovník k letci nedošel.");
        }

        /// <summary>
        /// Bod na vlastní budově: bod na zemi v jejím středu (bez cíle), jednotka dojde
        /// co nejblíž a zůstane stát (jako od úkolu 4.4).
        /// </summary>
        [Fact]
        public void OwnBuilding_UnitStandsNextToIt()
        {
            Simulation simulation = CreateScene(out Building barracks, out _, enemyBuilding: false);
            World world = simulation.World;
            Building own = world.Place(Me, "elves_main_building", 40, Row);
            SetRally(simulation, barracks, own.Id);
            Assert.False(barracks.RallyTargetId.IsValid);
            Assert.Equal(CombatGeometry.RectCenter(own.Origin, own.Width, own.Height), barracks.RallyPoint);

            simulation.Order(tick => new ProduceUnitCommand(Me, tick, barracks.Id, CombatWorld.Fighter));
            Entity fighter = WaitForUnit(simulation, CombatWorld.Fighter);
            simulation.RunUntil(() => !fighter.HasMoveTarget, 400, "bojovník dojde k vlastní budově");

            Assert.False(fighter.Combatant!.HasTarget);
            long edge = CombatGeometry.DistanceSquaredToRectRaw(fighter.Position, own.Origin, own.Width, own.Height);
            Fix two = Fix.FromInt(2);
            Assert.True(edge <= two.Raw * two.Raw, "Bojovník nestojí u budovy.");
        }

        /// <summary>
        /// Stavitel s bodem na nepřátelské budově (PROVIZORNÍ) jen dojde k ní a neútočí.
        /// </summary>
        [Fact]
        public void Builder_WithRallyOnEnemyBuilding_DoesNotAttack()
        {
            Simulation simulation = CreateScene(out _, out Building enemy);
            World world = simulation.World;
            Building main = world.Place(Me, "elves_main_building", 19, Row + 8);
            simulation.Run(1);
            SetRally(simulation, main, enemy.Id);

            simulation.Order(tick => new ProduceUnitCommand(Me, tick, main.Id, "elves_builder"));
            Entity builder = WaitForUnit(simulation, "elves_builder", 200);
            simulation.RunUntil(() =>
            {
                Assert.Equal(AttackMode.None, builder.Combatant!.Mode);
                return !builder.HasMoveTarget;
            }, 400, "stavitel dojde k nepřátelské budově");
            simulation.Run(50);
            Assert.Equal(0, enemy.DamageTaken);
        }

        /// <summary>
        /// Cíl v mlze: bod na nepřátelské jednotce, která pak odejde z dohledu. Bod
        /// zůstane na místě, kde ji tým viděl naposledy; nová jednotka tam dojde
        /// a podle pravidel útoku za pohybu zůstane stát (cíl nevidí, neútočí).
        /// </summary>
        [Fact]
        public void TargetInFog_UnitWalksToLastKnownPlace()
        {
            Simulation simulation = CreateScene(out Building barracks, out _, enemyBuilding: false);
            World world = simulation.World;
            Entity runner = world.Spawn(Foe, CombatWorld.Dummy, 27, Row + 1);
            simulation.Run(1);
            SetRally(simulation, barracks, runner.Id);

            simulation.Order(tick => new MoveCommand(Foe, tick, runner.Id, new TileCoord(27, 120).Center));
            int team = world.TeamOf(Me);
            simulation.RunUntil(() => !IsVisible(world, team, runner.Position), 300, "terč zmizí z dohledu");
            simulation.Run(5);
            FixVec2 lastKnown = barracks.RallyPoint;
            Assert.Equal(runner.Id, barracks.RallyTargetId);
            Assert.True(runner.Position.Y > lastKnown.Y + Fix.One, "Bod se posouvá i za neviditelným cílem.");

            simulation.Order(tick => new ProduceUnitCommand(Me, tick, barracks.Id, CombatWorld.Fighter));
            Entity fighter = WaitForUnit(simulation, CombatWorld.Fighter);
            simulation.RunUntil(() => !fighter.HasMoveTarget && !fighter.Combatant!.HasTarget, 600, "bojovník dojde na poslední známé místo");

            Assert.True(FixVec2.Distance(fighter.Position, lastKnown) <= Fix.FromInt(2), "Bojovník nedošel na poslední známé místo.");
            Assert.False(fighter.Combatant!.HasAttackMove);
            Assert.Equal(Fix.FromInt(500), runner.Hp());
        }

        /// <summary>
        /// Nepřátelská budova, kterou tým viděl a teď je v mlze, je platný cíl bodu
        /// (znalost týmu). Budova, kterou tým nikdy neviděl, a nepřátelská jednotka
        /// mimo dohled se odmítnou.
        /// </summary>
        [Fact]
        public void Validation_UsesTeamKnowledge()
        {
            Simulation simulation = CreateScene(out Building barracks, out _, enemyBuilding: false);
            World world = simulation.World;
            Building unseen = world.Place(Foe, "undead_barracks", 100, 100);
            Building remembered = world.Place(Foe, "undead_barracks", 60, Row);
            Entity hiddenUnit = world.Spawn(Foe, CombatWorld.Dummy, 90, 30);
            Entity scout = world.Spawn(Me, CombatWorld.Fighter, 58, Row - 4);
            simulation.Run(1);

            simulation.MoveTo(Me, 20, 20, scout);
            int team = world.TeamOf(Me);
            simulation.RunUntil(() => !AnyTileVisible(world, team, remembered), 600, "průzkumník odejde");

            Assert.True(SetRallyPointCommand.OnObject(Me, world.CurrentTick, barracks.Id, remembered.Id).IsValid(world));
            Assert.False(SetRallyPointCommand.OnObject(Me, world.CurrentTick, barracks.Id, unseen.Id).IsValid(world));
            Assert.False(SetRallyPointCommand.OnObject(Me, world.CurrentTick, barracks.Id, hiddenUnit.Id).IsValid(world));
        }

        /// <summary>
        /// TEST DETERMINISMU: dvě simulace se stejným bodem na objektu a výrobou mají
        /// 1 100 kroků v každém kroku stejný hash; budova opravdu padla.
        /// </summary>
        [Fact]
        public void RallyOnObject_IsDeterministic()
        {
            Simulation first = CreateBattle(out Building target);
            Simulation second = CreateBattle(out _);
            for (int tick = 0; tick < 1100; tick++)
            {
                first.Step(System.Array.Empty<Command>());
                second.Step(System.Array.Empty<Command>());
                Assert.Equal(first.World.ComputeHash(), second.World.ComputeHash());
            }

            Assert.False(first.World.TryGetBuilding(target.Id, out _), "Budova nepadla – test nic neověřuje.");
        }

        /// <summary>
        /// Uložení hry s bodem na objektu (budova) a jednotkou, která na cíl bodu útočí:
        /// hash po načtení je stejný a obě simulace pak běží 600 kroků stejně.
        /// </summary>
        [Fact]
        public void Snapshot_WithRallyOnObject_RestoresIdentically()
        {
            Simulation original = CreateBattle(out Building target);
            original.RunUntil(() => target.DamageTaken > 0, 600, "boj začne");
            Assert.Contains(original.World.Buildings, b => b.RallyTargetId.IsValid);
            Assert.Contains(original.World.Entities, e => e.Combatant != null && e.Combatant.AttackMoveObjective.IsValid);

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
        /// Scéna: moje testovací kasárna na [20, 60], nepřátelská kasárna na [29, 60]
        /// (v dohledu mých kasáren – tým je zná) a nepřátelská hlavní budova daleko
        /// (nepřítel po zničení kasáren neprohraje). Vrací simulaci po prvním kroku
        /// (znalost týmů je aktuální). Startovní suroviny „high“ (400 bohatství).
        /// </summary>
        private static Simulation CreateScene(out Building barracks, out Building enemy, bool enemyBuilding = true)
        {
            Simulation simulation = CombatWorld.CreateWith("high", 1);
            World world = simulation.World;
            barracks = world.Place(Me, CombatWorld.TestBarracks, 20, Row);
            enemy = enemyBuilding ? world.Place(Foe, "undead_barracks", 29, Row) : null!;
            if (enemyBuilding)
            {
                world.Place(Foe, "undead_main_building", 110, 110);
            }

            simulation.Run(1);
            return simulation;
        }

        /// <summary>Scéna determinismu / uložení: bod na nepřátelských kasárnách a dvě jednotky ve výrobě.</summary>
        private static Simulation CreateBattle(out Building target)
        {
            Simulation simulation = CreateScene(out Building barracks, out target);
            SetRally(simulation, barracks, target.Id);
            simulation.Order(tick => new ProduceUnitCommand(Me, tick, barracks.Id, CombatWorld.Fighter));
            simulation.Order(tick => new ProduceUnitCommand(Me, tick, barracks.Id, CombatWorld.Shooter));
            return simulation;
        }

        /// <summary>Vidí tým dlaždici pod bodem <paramref name="position"/>?</summary>
        private static bool IsVisible(World world, int team, FixVec2 position)
        {
            return world.Fog.GetVisibility(team, TileCoord.FromPosition(position)) == TileVisibility.Visible;
        }

        /// <summary>Vidí tým aspoň jednu dlaždici budovy?</summary>
        private static bool AnyTileVisible(World world, int team, Building building)
        {
            for (int y = 0; y < building.Height; y++)
            {
                for (int x = 0; x < building.Width; x++)
                {
                    var tile = new TileCoord(building.Origin.X + x, building.Origin.Y + y);
                    if (world.Fog.GetVisibility(team, tile) == TileVisibility.Visible)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Nastaví budově bod shromáždění na objekt (příkaz se musí přijmout).</summary>
        private static void SetRally(Simulation simulation, Building building, EntityId objectId)
        {
            Assert.True(SetRallyPointCommand.OnObject(Me, simulation.World.CurrentTick, building.Id, objectId).IsValid(simulation.World));
            simulation.Order(tick => SetRallyPointCommand.OnObject(Me, tick, building.Id, objectId));
        }

        /// <summary>Počká, až vznikne jednotka typu <paramref name="unitId"/> hráče <see cref="Me"/>, a vrátí ji.</summary>
        private static Entity WaitForUnit(Simulation simulation, string unitId, int maxTicks = ProductionTicks)
        {
            Entity? unit = null;
            simulation.RunUntil(() =>
            {
                unit = simulation.World.Entities.FirstOrDefault(e => e.OwnerId == Me && e.UnitType != null && e.UnitType.Id == unitId);
                return unit != null;
            }, maxTicks, "vznikne jednotka " + unitId);
            return unit!;
        }
    }
}
