using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rts.Game.Logic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Game.Tests
{
    /// <summary>
    /// Doplňky úkolu 6.4: odebrání z výběru, nabídka staveb, seslání schopnosti
    /// a zobrazení bodu shromáždění.
    /// </summary>
    public class PanelActionTests
    {
        private const int Me = 0;
        private const int Foe = 1;

        /// <summary>
        /// Shift + klik: odebere jen danou jednotku; po poslední je výběr prázdný (druh
        /// None), ne „vlastní jednotky“ bez jednotek. Nevybraná jednotka se NEPŘIDÁ.
        /// </summary>
        [Fact]
        public void RemoveUnit_ShrinksSelection()
        {
            GameSession session = CreateSession();
            List<EntityId> ids = Units(session, Me).Take(3).Select(unit => unit.Id).ToList();
            var selection = new Selection();
            selection.SetUnits(ids);

            selection.RemoveUnit(ids[1]);
            Assert.Equal(new[] { ids[0], ids[2] }, selection.Units);
            selection.RemoveUnit(ids[1]);
            Assert.Equal(2, selection.Units.Count);

            selection.RemoveUnit(ids[0]);
            selection.RemoveUnit(ids[2]);
            Assert.Equal(SelectionKind.None, selection.Kind);
        }

        /// <summary>
        /// Stavitel nabízí všechny budovy z <c>can_build</c> v pořadí dat s cenou; zkratku B
        /// má právě ta, kterou klávesa opravdu staví. Víc stavitelů nabídku nezdvojí,
        /// bojovník žádnou nemá.
        /// </summary>
        [Fact]
        public void BuildMenu_ListsBuildingsOfBuilder()
        {
            GameSession session = CreateSession();
            List<Entity> builders = Units(session, Me).Where(unit => unit.Constructor != null).ToList();
            SelectionPanelContent one = Describe(session, builders.Take(1));
            Assert.Equal(builders[0].UnitType!.CanBuild, one.BuildOptions.Select(option => option.BuildingId));
            Assert.All(one.BuildOptions, option => Assert.Equal(session.Data.GetBuilding(option.BuildingId).Cost, option.Cost));

            string shortcut = BuildTool.BarracksFor(session.World, session.Data, builders)!.Id;
            Assert.Equal(shortcut, Assert.Single(one.BuildOptions, option => option.HasShortcut).BuildingId);

            Assert.Equal(one.BuildOptions.Count, Describe(session, builders).BuildOptions.Count);
            Assert.Empty(Describe(session, Units(session, Me).Where(unit => unit.Constructor == null).Take(1)).BuildOptions);
        }

        /// <summary>Dostupnost v nabídce sleduje zásobu: bez surovin nedostupné, po přidání dostupné.</summary>
        [Fact]
        public void BuildMenu_AffordabilityFollowsStock()
        {
            GameSession session = CreateSession();
            Entity builder = Units(session, Me).First(unit => unit.Constructor != null);
            bool AllAffordable() => Describe(session, new[] { builder }).BuildOptions.All(option => option.CanAfford);
            Assert.False(AllAffordable());

            // Ukázkový zápas má ladicí příkazy povolené (panel F3).
            session.Issue(new DebugAddResourcesCommand(Me, session.CommandTick, 5000));
            session.RunTick();
            session.RunTick();
            Assert.True(AllAffordable());
        }

        /// <summary>Cizí viditelný stavitel nabídku nemá – nejde mu poručit.</summary>
        [Fact]
        public void BuildMenu_NotForForeignUnit()
        {
            GameSession session = CreateSession();
            session.Viewer.FogTeam = ViewerPerspective.NoFog;
            var selection = new Selection();
            selection.SetSingle(Units(session, Foe).First(unit => unit.Constructor != null).Id, SelectionKind.Foreign);
            SelectionPanelContent content = SelectionPanelBuilder.Describe(session.World, session.Data, session.Viewer, selection);
            Assert.Empty(content.BuildOptions);
            Assert.False(content.Unit!.IsOwn);
        }

        /// <summary>
        /// Klávesy: jen aktivní schopnosti. Pasivní (první v datech) klávesu nemá, aktivní
        /// za ní dostane Q – a panel i ovládání se shodnou na stejném čísle.
        /// </summary>
        [Fact]
        public void AbilitySlots_SkipPassiveAbilities()
        {
            using var scene = new AbilityScene();
            UnitDef type = scene.Caster.UnitType!;
            Assert.Equal(AbilityTool.NoSlot, AbilityTool.SlotOf(type, 0));
            Assert.Equal(0, AbilityTool.SlotOf(type, 1));
            Assert.Equal(AbilityScene.Missile, AbilityTool.InSlot(type, 0)!.Id);
            Assert.Null(AbilityTool.InSlot(type, 1));
            Assert.Null(AbilityTool.InSlot(type, AbilityTool.NoSlot));

            UnitPanelInfo info = Describe(scene.Session, new[] { scene.Caster }).Unit!;
            Assert.True(info.IsOwn);
            Assert.Equal(new[] { AbilityTool.NoSlot, 0 }, info.Abilities.Select(ability => ability.Slot));
        }

        /// <summary>
        /// Celá cesta: cíl → <see cref="UseAbilityCommand"/> → simulace sešle, odečte manu
        /// a spustí cooldown; další seslání se hned odmítne jako nepřipravené.
        /// </summary>
        [Fact]
        public void Ability_IsCastOnEnemy_ThenCoolsDown()
        {
            using var scene = new AbilityScene();
            GameSession session = scene.Session;
            Assert.Equal(AbilityProblem.None, UseAbilityCommand.CheckCaster(session.World, Me, scene.Caster.Id, AbilityScene.Missile));

            IssuedOrder order = Cast(scene, PickTarget.ForUnit(scene.Enemy), out AbilityProblem problem);
            Assert.Equal(AbilityProblem.None, problem);
            Assert.Equal(OrderKind.Ability, order.Kind);
            Assert.IsType<UseAbilityCommand>(Assert.Single(order.Commands));

            session.Issue(order);
            for (int i = 0; i < 40 && scene.Caster.Combatant!.AbilityCooldowns[1] == 0; i++)
            {
                session.RunTick();
            }

            Assert.True(scene.Caster.Combatant!.AbilityCooldowns[1] > 0, "Schopnost se neseslala.");
            Assert.Equal(AbilityProblem.NotReady, UseAbilityCommand.CheckCaster(session.World, Me, scene.Caster.Id, AbilityScene.Missile));
        }

        /// <summary>
        /// Neplatný cíl (zem, vlastní jednotka) ani víc vybraných jednotek příkaz nevytvoří
        /// a vrátí důvod pro hráče.
        /// </summary>
        [Fact]
        public void Ability_InvalidTargetOrSelection_GivesReason()
        {
            using var scene = new AbilityScene();
            Assert.Empty(Cast(scene, PickTarget.None, out AbilityProblem problem).Commands);
            Assert.Equal(AbilityProblem.InvalidTarget, problem);
            Assert.Empty(Cast(scene, PickTarget.ForUnit(scene.Caster), out problem).Commands);
            Assert.Equal(AbilityProblem.InvalidTarget, problem);

            var two = new Selection();
            two.SetUnits(Units(scene.Session, Me).Take(2).Select(unit => unit.Id));
            Assert.Null(AbilityTool.CasterOf(scene.Session.World, Me, two));
        }

        /// <summary>Bod na zemi, na ložisku a zrušený bod; cizí hráč bod nepřítele nevidí.</summary>
        [Fact]
        public void Rally_GroundAndDeposit()
        {
            GameSession session = CreateSession();
            Building main = session.World.Buildings.First(building => building.OwnerId == Me);
            Assert.Null(Rally(session, main));

            FixVec2 point = new TileCoord(60, 60).Center;
            Run(session, new SetRallyPointCommand(Me, session.CommandTick, main.Id, point));
            RallyPointInfo ground = Rally(session, main)!;
            Assert.Equal((RallyKind.Ground, point, 0f), (ground.Kind, ground.Point, ground.TargetRadius));

            ResourceDeposit deposit = session.World.Deposits[0];
            Run(session, new SetRallyPointCommand(Me, session.CommandTick, main.Id, deposit.Id));
            RallyPointInfo gather = Rally(session, main)!;
            Assert.Equal(RallyKind.Deposit, gather.Kind);
            Assert.Equal(deposit.Type.Name, gather.TargetName);

            Assert.Null(RallyPointInfo.Of(session.World, new ViewerPerspective(Foe, ViewerPerspective.NoFog), main.Id));
        }

        /// <summary>Spřátelená jednotka: druh Friendly a zobrazení sleduje jednotku.</summary>
        [Fact]
        public void Rally_FriendlyUnit_IsFollowed()
        {
            GameSession session = CreateSession();
            Building main = session.World.Buildings.First(building => building.OwnerId == Me);
            Entity friend = Units(session, Me)[0];
            Run(session, SetRallyPointCommand.OnObject(Me, session.CommandTick, main.Id, friend.Id));
            RallyPointInfo info = Rally(session, main)!;
            Assert.Equal((RallyKind.Friendly, friend.Id), (info.Kind, info.VisibleUnit));
        }

        /// <summary>
        /// MLHA VÁLKY: bod na nepřátelské jednotce ji sleduje, jen dokud ji tým vidí. V mlze
        /// zůstane na posledním známém místě a neprozradí, kam jednotka odešla.
        /// </summary>
        [Fact]
        public void Rally_EnemyUnitInFog_StaysAtLastKnownPlace()
        {
            GameSession session = CreateSession();
            World world = session.World;
            Building main = world.Buildings.First(building => building.OwnerId == Me);
            var near = new TileCoord(main.Origin.X + 8, main.Origin.Y + 8);
            Run(session, new DebugCreateUnitCommand(Me, session.CommandTick, "undead_builder", Foe, near.Center));
            Entity enemy = world.Entities[^1];
            Run(session, SetRallyPointCommand.OnObject(Me, session.CommandTick, main.Id, enemy.Id));
            Assert.Equal((RallyKind.Enemy, enemy.Id), (Rally(session, main)!.Kind, Rally(session, main)!.VisibleUnit));

            // Uteče do mlhy (ukázková armáda ji nepronásleduje daleko a stavitel se nebrání).
            session.Issue(new MoveCommand(Foe, session.CommandTick, new[] { enemy.Id }, world.Map.StartPositions[Foe].Center));
            for (int i = 0; i < 600 && world.TryGetEntity(enemy.Id, out _) && session.Viewer.IsUnitVisible(world, enemy); i++)
            {
                session.RunTick();
            }

            Assert.True(world.TryGetEntity(enemy.Id, out _), "Stavitel měl utéct živý – scéna testu neplatí.");
            FixVec2 lastSeen = Rally(session, main)!.Point;
            for (int i = 0; i < 20; i++)
            {
                session.RunTick();
            }

            RallyPointInfo info = Rally(session, main)!;
            Assert.Equal(EntityId.None, info.VisibleUnit);
            Assert.Equal(lastSeen, info.Point);
            Assert.NotEqual(enemy.Position, info.Point);
        }

        private static GameSession CreateSession() => new GameSession(RepoPaths.DataDirectory, TestMaps.TwoPlayerMapFile, 3, Me);

        private static List<Entity> Units(GameSession session, int owner) => session.World.Entities.Where(unit => unit.OwnerId == owner).ToList();

        private static SelectionPanelContent Describe(GameSession session, IEnumerable<Entity> units)
        {
            var selection = new Selection();
            selection.SetUnits(units.Select(unit => unit.Id));
            return SelectionPanelBuilder.Describe(session.World, session.Data, session.Viewer, selection);
        }

        private static RallyPointInfo? Rally(GameSession session, Building building) => RallyPointInfo.Of(session.World, session.Viewer, building.Id);

        private static IssuedOrder Cast(AbilityScene scene, PickTarget target, out AbilityProblem problem)
        {
            var selection = new Selection();
            selection.SetUnits(new[] { scene.Caster.Id });
            return OrderResolver.Ability(scene.Session.World, Me, scene.Session.CommandTick, selection, AbilityScene.Missile, target, out problem);
        }

        /// <summary>Zadá příkaz a počká, až se po zpoždění vykoná.</summary>
        private static void Run(GameSession session, Command command)
        {
            session.Issue(command);
            session.RunTick();
            session.RunTick();
        }

        /// <summary>
        /// Zápas s dočasnou kopií dat, kde má elfí střelec pasivní a aktivní schopnost
        /// (skutečné jednotky ras zatím žádné nemají), a nepřítelem poblíž.
        /// </summary>
        private sealed class AbilityScene : IDisposable
        {
            public const string Missile = "test_missile";
            private const string Evasion = "test_evasion";
            private readonly string directory = Path.Combine(Path.GetTempPath(), "rts-ability-test-" + Guid.NewGuid().ToString("N"));

            public AbilityScene()
            {
                foreach (string file in Directory.GetFiles(RepoPaths.DataDirectory, "*", SearchOption.AllDirectories))
                {
                    string target = Path.Combine(directory, Path.GetRelativePath(RepoPaths.DataDirectory, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target);
                }

                WriteAbility(Evasion, "passive", 0, 0, 0, "{ \"type\": \"evade\", \"chance_percent\": 20 }");
                WriteAbility(Missile, "active", 50, 30, 6, "{ \"type\": \"damage\", \"amount\": 40, \"damage_type\": \"magic\" }");
                string archer = Path.Combine(directory, "races", "elves", "units", "elves_archer.json");
                File.WriteAllText(archer, File.ReadAllText(archer)
                    .Replace("\"abilities\": []", "\"abilities\": [\"" + Evasion + "\", \"" + Missile + "\"]", StringComparison.Ordinal)
                    .Replace("\"max_mana\": 0", "\"max_mana\": 100", StringComparison.Ordinal));

                Session = new GameSession(directory, TestMaps.TwoPlayerMapFile, 3, Me);
                Caster = Units(Session, Me).First(unit => unit.UnitType!.Id == "elves_archer");
                Run(Session, new DebugCreateUnitCommand(Me, Session.CommandTick, "undead_warrior", Foe, Caster.Position));
                Enemy = Session.World.Entities[^1];
            }

            public GameSession Session { get; }

            public Entity Caster { get; }

            public Entity Enemy { get; }

            public void Dispose() => Directory.Delete(directory, recursive: true);

            private void WriteAbility(string id, string type, int cooldown, int mana, int range, string effect)
            {
                string path = Path.Combine(directory, "abilities", id + ".json");
                File.WriteAllText(path, "{ \"id\": \"" + id + "\", \"name\": \"" + id + "\", \"description\": \"test\", \"type\": \"" + type
                    + "\", \"cooldown\": " + cooldown + ", \"mana_cost\": " + mana + ", \"cost\": {}, \"range\": " + range + ", \"effects\": [ " + effect + " ] }");
            }
        }
    }
}
