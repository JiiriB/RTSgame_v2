using System.Collections.Generic;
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
    /// Testy spodního panelu výběru z úkolu 6.4 (<see cref="SelectionPanelBuilder"/>,
    /// <see cref="PanelFormat"/>, <see cref="Portrait"/>): co panel ukáže pro jednu
    /// jednotku, víc jednotek a budovu – a hlavně co NESMÍ prozradit z mlhy války.
    /// </summary>
    public class SelectionPanelTests
    {
        private const int Me = 0;
        private const int Enemy = 1;

        private static GameSession CreateSession() => new GameSession(RepoPaths.DataDirectory, TestMaps.TwoPlayerMapFile, 42, Me);

        private static SelectionPanelContent Describe(GameSession session, Selection selection) =>
            SelectionPanelBuilder.Describe(session.World, session.Data, session.Viewer, selection);

        private static Entity FirstUnit(GameSession session, int owner, string typeId) =>
            session.World.Entities.First(entity => entity.OwnerId == owner && entity.UnitType?.Id == typeId);

        private static Building MainBuilding(GameSession session, int owner) =>
            session.World.Buildings.First(building => building.OwnerId == owner);

        /// <summary>
        /// Jedna vlastní jednotka: statistiky odpovídají datům (elfí střelec –
        /// brnění 1 lehké, poškození 18 průrazné, dosah 7, rychlost 3/10 za krok =
        /// 3 dlaždice za sekundu), životy ze stavu a portrét v barvě typu a hráče.
        /// </summary>
        [Fact]
        public void SingleUnit_ShowsStatsFromData()
        {
            GameSession session = CreateSession();
            Entity archer = FirstUnit(session, Me, "elves_archer");
            var selection = new Selection();
            selection.SetUnits(new[] { archer.Id });

            SelectionPanelContent content = Describe(session, selection);

            Assert.Equal(SelectionPanelKind.SingleUnit, content.Kind);
            UnitPanelInfo unit = content.Unit!;
            Assert.Equal("Elfí střelec", unit.Name);
            Assert.Equal(420, unit.MaxHp);
            Assert.Equal(420, unit.Hp);
            Assert.Equal(1, unit.Armor);
            Assert.Equal("Lehké", unit.ArmorTypeName);
            Assert.Equal(18, unit.Damage);
            Assert.Equal("Průrazný", unit.DamageTypeName);
            Assert.Equal("7", unit.RangeText);
            Assert.Equal("3", unit.SpeedText);
            Assert.Equal("Stř", unit.Portrait.Initials); // visual.label z dat
            Assert.Equal(PlayerPalette.Get(Me), unit.Portrait.Frame);
            Assert.Empty(unit.Abilities);
        }

        /// <summary>
        /// Víc vlastních jednotek = mřížka ikon v pořadí výběru, s podílem životů;
        /// klíč rozložení se změní, když se výběr změní (panel se přestaví).
        /// </summary>
        [Fact]
        public void MultipleUnits_GridWithHealth_KeyFollowsSelection()
        {
            GameSession session = CreateSession();
            List<EntityId> mine = session.World.Entities.Where(entity => entity.OwnerId == Me).Select(entity => entity.Id).ToList();
            var selection = new Selection();
            selection.SetUnits(mine);

            SelectionPanelContent content = Describe(session, selection);

            Assert.Equal(SelectionPanelKind.UnitGrid, content.Kind);
            Assert.Equal(mine, content.Grid.Select(entry => entry.Id));
            Assert.All(content.Grid, entry => Assert.Equal(1f, entry.HpFraction));
            Assert.Equal(0, content.GridOverflow);

            selection.SetUnits(mine.Take(2));
            Assert.NotEqual(content.LayoutKey, Describe(session, selection).LayoutKey);
        }

        /// <summary>
        /// Nad <see cref="SelectionPanelBuilder.MaxGridEntries"/> jednotek se mřížka
        /// ořízne a zbytek se ukáže jako počet („+N“) – panel nepřeteče.
        /// </summary>
        [Fact]
        public void TooManyUnits_GridIsCapped()
        {
            GameSession session = CreateSession();
            Entity template = FirstUnit(session, Me, "elves_warrior");
            var ids = new List<EntityId>();
            for (int i = 0; i < SelectionPanelBuilder.MaxGridEntries + 5; i++)
            {
                ids.Add(session.World.CreateUnit(Me, template.UnitType!, template.Position).Id);
            }

            var selection = new Selection();
            selection.SetUnits(ids);
            SelectionPanelContent content = Describe(session, selection);

            Assert.Equal(SelectionPanelBuilder.MaxGridEntries, content.Grid.Count);
            Assert.Equal(5, content.GridOverflow);
        }

        /// <summary>
        /// MLHA VÁLKY: nepřátelská jednotka mimo dohled se nepopíše (panel by
        /// prozradil její životy). Bez mlhy (ladicí pohled) se popíše.
        /// </summary>
        [Fact]
        public void ForeignUnitInFog_IsNotDescribed()
        {
            GameSession session = CreateSession();
            Entity enemy = session.World.Entities.First(entity => entity.OwnerId == Enemy);
            var selection = new Selection();
            selection.SetSingle(enemy.Id, SelectionKind.Foreign);

            Assert.False(session.Viewer.IsUnitVisible(session.World, enemy));
            Assert.Equal(SelectionPanelKind.None, Describe(session, selection).Kind);

            session.Viewer.FogTeam = ViewerPerspective.NoFog;
            Assert.Equal(SelectionPanelKind.SingleUnit, Describe(session, selection).Kind);
        }

        /// <summary>
        /// Vlastní hotová budova: životy, tlačítka výroby podle <c>produces</c> s cenou
        /// a dostupností, prázdná fronta s limitem z pravidel zápasu.
        /// </summary>
        [Fact]
        public void OwnBuilding_ShowsProduceOptions()
        {
            GameSession session = CreateSession();
            Building main = MainBuilding(session, Me);
            var selection = new Selection();
            selection.SetSingle(main.Id, SelectionKind.OwnBuilding);

            SelectionPanelContent content = Describe(session, selection);

            BuildingPanelInfo building = Assert.IsType<BuildingPanelInfo>(content.Building);
            Assert.Equal(SelectionPanelKind.Building, content.Kind);
            Assert.True(building.IsOwn && building.IsLive);
            Assert.Equal(main.Type.MaxHp, building.Hp);
            Assert.Equal(main.Type.Produces, building.Options.Select(option => option.UnitId));
            Assert.All(building.Options, option => Assert.True(option.CanAfford));
            Assert.Empty(building.Queue);
            Assert.Equal(session.World.ProductionQueueLimit, building.QueueLimit);
        }

        /// <summary>
        /// Fronta výroby: po příkazu se položka objeví v panelu, první má průběh
        /// rostoucí s kroky, a klíč rozložení se změní (panel přidá slot).
        /// Panel přitom jen čte – položku vložil Command.
        /// </summary>
        [Fact]
        public void Queue_AppearsWithProgress()
        {
            GameSession session = CreateSession();
            Building main = MainBuilding(session, Me);
            var selection = new Selection();
            selection.SetSingle(main.Id, SelectionKind.OwnBuilding);
            string emptyKey = Describe(session, selection).LayoutKey;

            session.Issue(new ProduceUnitCommand(Me, session.CommandTick, main.Id, main.Type.Produces[0]));
            for (int i = 0; i < 20; i++)
            {
                session.RunTick();
            }

            SelectionPanelContent content = Describe(session, selection);
            QueueSlotInfo slot = Assert.Single(content.Building!.Queue);
            Assert.Equal(main.ProductionQueue[0].Id, slot.ItemId);
            Assert.InRange(slot.Progress, 0.01f, 0.99f);
            Assert.NotEqual(emptyKey, content.LayoutKey);
        }

        /// <summary>
        /// MLHA VÁLKY: nepřátelská budova, o které tým neví, se nepopíše. Viditelná
        /// (zde bez mlhy) se popíše se životy, ale BEZ fronty a tlačítek výroby –
        /// co nepřítel vyrábí, hráč nesmí vidět.
        /// </summary>
        [Fact]
        public void EnemyBuilding_NoQueueEvenWhenVisible()
        {
            GameSession session = CreateSession();
            Building enemy = MainBuilding(session, Enemy);
            session.Issue(new ProduceUnitCommand(Enemy, session.CommandTick, enemy.Id, enemy.Type.Produces[0]));
            session.RunTick();
            session.RunTick();
            Assert.NotEmpty(enemy.ProductionQueue);
            var selection = new Selection();
            selection.SetSingle(enemy.Id, SelectionKind.Foreign);

            Assert.Equal(SelectionPanelKind.None, Describe(session, selection).Kind);

            session.Viewer.FogTeam = ViewerPerspective.NoFog;
            BuildingPanelInfo building = Describe(session, selection).Building!;
            Assert.False(building.IsOwn);
            Assert.True(building.IsLive);
            Assert.Empty(building.Queue);
            Assert.Empty(building.Options);
        }

        /// <summary>Formát čísel: nejvýš jedno desetinné místo s čárkou, sekundy a životy nahoru.</summary>
        [Fact]
        public void Format_DecimalsSecondsAndHp()
        {
            Assert.Equal("7", PanelFormat.Decimal(Fix.FromInt(7)));
            Assert.Equal("1,5", PanelFormat.Decimal(Fix.FromFraction(3, 2)));
            Assert.Equal("2,5", PanelFormat.SpeedPerSecond(Fix.FromFraction(1, 4)));
            Assert.Equal(22, PanelFormat.CeilSeconds(220));
            Assert.Equal(1, PanelFormat.CeilSeconds(1));
            Assert.Equal(1, PanelFormat.CeilHp(Fix.FromFraction(3, 10)));
            Assert.Equal(5, PanelFormat.CeilHp(Fix.FromInt(5)));
        }

        /// <summary>Barva pruhu životů: nad 50 % zelená, nad 25 % žlutá, jinak červená.</summary>
        [Theory]
        [InlineData(1f, "healthy")]
        [InlineData(0.51f, "healthy")]
        [InlineData(0.5f, "wounded")]
        [InlineData(0.26f, "wounded")]
        [InlineData(0.25f, "critical")]
        [InlineData(0f, "critical")]
        public void HealthColor_ByFraction(float fraction, string expected)
        {
            RgbColor color = expected switch
            {
                "healthy" => PanelFormat.HealthyColor,
                "wounded" => PanelFormat.WoundedColor,
                _ => PanelFormat.CriticalColor,
            };
            Assert.Equal(color, PanelFormat.HealthColor(fraction));
        }

        /// <summary>
        /// Iniciály zástupného portrétu z názvu – záloha pro typy bez <c>visual.label</c>.
        /// Se zkratkou z dat má přednost zkratka.
        /// </summary>
        [Theory]
        [InlineData("Elfí střelec", "ES")]
        [InlineData("Kasárna", "Ka")]
        [InlineData("X", "X")]
        [InlineData("", "?")]
        public void Portrait_Initials(string name, string expected)
        {
            Assert.Equal(expected, Portrait.InitialsOf(name));
            Assert.Equal(expected, Portrait.LabelOf(new VisualDef(), name));
            Assert.Equal("Stř", Portrait.LabelOf(new VisualDef { Label = "Stř" }, name));
        }

        /// <summary>
        /// Cooldown schopnosti: podíl zbývajícího času (výška tmavého překryvu ikony);
        /// schopnost bez cooldownu (aura, pasivní) má překryv 0. Barva ikony podle druhu.
        /// </summary>
        [Fact]
        public void Ability_CooldownFractionAndIconColor()
        {
            Assert.Equal(0.25f, new AbilityInfo { CooldownTicks = 40, CooldownLeftTicks = 10 }.CooldownFraction);
            Assert.True(new AbilityInfo { CooldownTicks = 40, CooldownLeftTicks = 10 }.IsCoolingDown);
            Assert.Equal(0f, new AbilityInfo { CooldownTicks = 0, CooldownLeftTicks = 0 }.CooldownFraction);
            Assert.Equal(Portrait.AuraAbilityColor, Portrait.ForAbility(new AbilityDef { Name = "Aura léčení", Type = AbilityType.Aura }).Body);
        }

        /// <summary>Důvod čekání hotové jednotky má text; bez čekání žádný.</summary>
        [Fact]
        public void HoldText_OnlyWhenWaiting()
        {
            Assert.Null(PanelFormat.HoldText(ProductionHold.None));
            Assert.Equal("Jednotka nemůže opustit budovu.", PanelFormat.HoldText(ProductionHold.NoExit));
            Assert.Equal("Dosažen limit populace.", PanelFormat.HoldText(ProductionHold.PopulationLimit));
        }
    }
}
