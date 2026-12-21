using System.Collections.Generic;
using System.Linq;
using Rts.Game.Logic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Game.Tests
{
    /// <summary>
    /// Testy logiky HUD z úkolu 6.3: lišta surovin (<see cref="ResourceBar"/>),
    /// hlášky v levé části (<see cref="MessageFeed"/>) a jejich sběr v relaci.
    /// </summary>
    public class HudTests
    {
        /// <summary>Čas „teď“ v testech hlášek (s).</summary>
        private const double Now = 100.0;

        private static GameSession CreateSession() => new GameSession(RepoPaths.DataDirectory, TestMaps.TwoPlayerMapFile, 42, 0);

        private static PlayerNotification Notice(NotificationKind kind, string template, params string[] arguments) =>
            new PlayerNotification(0, 0, kind, BuildProblem.None, template, arguments);

        private static PlayerNotification IdleBuilder(int builderId) =>
            new PlayerNotification(0, 0, NotificationKind.NothingToGather, new EntityId(builderId), "Stavitel nemá co těžit.");

        /// <summary>
        /// Lišta má sloty v pořadí sady surovin RASY (ne natvrdo), s množstvím ze stavu
        /// a ikonou z dat – kdyby rasa surovinu nahradila, lišta se přizpůsobí sama.
        /// </summary>
        [Fact]
        public void Slots_FollowRaceResources_WithAmountsAndIcons()
        {
            GameSession session = CreateSession();
            PlayerResources resources = session.World.GetResources(0);

            List<ResourceSlot> slots = ResourceBar.Slots(session.World, session.Data, 0);

            Assert.Equal(resources.ResourceIds, slots.Select(slot => slot.Id));
            Assert.Equal(resources.Amounts, slots.Select(slot => slot.Amount));
            Assert.All(slots, slot => Assert.Equal("res://2Ddata/" + slot.Id + ".png", slot.IconPath));
            Assert.Contains(slots, slot => slot.Id == "wood" && slot.Name == "Dřevo");
        }

        /// <summary>
        /// Barva populace podle zadání: menší než limit = bílá, rovná = žlutá,
        /// větší = červená. Hlídá i hranice (limit − 1, limit, limit + 1).
        /// </summary>
        [Theory]
        [InlineData(0, 200, PopulationState.BelowLimit)]
        [InlineData(199, 200, PopulationState.BelowLimit)]
        [InlineData(200, 200, PopulationState.AtLimit)]
        [InlineData(201, 200, PopulationState.OverLimit)]
        [InlineData(260, 200, PopulationState.OverLimit)]
        public void Population_IsClassifiedAgainstLimit(int population, int limit, PopulationState expected)
        {
            Assert.Equal(expected, ResourceBar.Classify(population, limit));
        }

        /// <summary>Tři stavy mají tři různé barvy; pod limitem je text bílý.</summary>
        [Fact]
        public void PopulationColors_WhiteYellowRed()
        {
            Assert.Equal(new RgbColor(1f, 1f, 1f), ResourceBar.ColorOf(PopulationState.BelowLimit));
            Assert.Equal(ResourceBar.AtLimitColor, ResourceBar.ColorOf(PopulationState.AtLimit));
            Assert.Equal(ResourceBar.OverLimitColor, ResourceBar.ColorOf(PopulationState.OverLimit));
            Assert.NotEqual(ResourceBar.AtLimitColor, ResourceBar.OverLimitColor);
            Assert.Equal("12 / 200", ResourceBar.PopulationText(12, 200));
        }

        /// <summary>
        /// Překlad: šablona i každý argument se přeloží ZVLÁŠŤ a pak složí (gettext).
        /// Bez překladu (identita) vyjde původní česká věta.
        /// </summary>
        [Fact]
        public void Translate_TemplateAndArgumentsSeparately()
        {
            var dictionary = new Dictionary<string, string>
            {
                ["Stavba dokončena: {0}."] = "Construction complete: {0}.",
                ["Kasárna"] = "Barracks",
            };
            PlayerNotification notice = Notice(NotificationKind.BuildCompleted, "Stavba dokončena: {0}.", "Kasárna");

            Assert.Equal("Construction complete: Barracks.", MessageFeed.Translate(notice, key => dictionary.TryGetValue(key, out string? value) ? value : key));
            Assert.Equal("Stavba dokončena: Kasárna.", MessageFeed.Translate(notice, key => key));
        }

        /// <summary>
        /// Stejná hláška se sloučí do jednoho řádku s počtem a jednotky se nasčítají –
        /// pět stavitelů bez práce = jeden řádek „(×5)“, klik vybere všech pět.
        /// </summary>
        [Fact]
        public void SameMessage_IsMerged_WithCountAndSubjects()
        {
            var feed = new MessageFeed();
            for (int id = 1; id <= 5; id++)
            {
                feed.Add(IdleBuilder(id), Now);
            }

            FeedMessage message = Assert.Single(feed.Messages);
            Assert.Equal(5, message.Count);
            Assert.Equal("Stavitel nemá co těžit. (×5)", message.DisplayText);
            Assert.Equal(Enumerable.Range(1, 5).Select(id => new EntityId(id)), message.Subjects);
            Assert.True(message.SelectsUnits);
        }

        /// <summary>
        /// Hláška zmizí po <see cref="MessageFeed.LifetimeSeconds"/>; opakování její čas
        /// prodlouží a přesune ji dolů mezi nejnovější.
        /// </summary>
        [Fact]
        public void Messages_Expire_RepeatExtendsAndMovesToBottom()
        {
            var feed = new MessageFeed(lifetimeSeconds: 8.0);
            feed.Add(Notice(NotificationKind.BuildCompleted, "A"), Now);
            feed.Add(Notice(NotificationKind.BuildCompleted, "B"), Now + 1);
            feed.Add(Notice(NotificationKind.BuildCompleted, "A"), Now + 5);

            Assert.Equal(new[] { "B", "A" }, feed.Messages.Select(message => message.Text));

            feed.Expire(Now + 8.5);
            Assert.Equal(new[] { "B", "A" }, feed.Messages.Select(message => message.Text));

            feed.Expire(Now + 9);
            Assert.Equal("A", Assert.Single(feed.Messages).Text);

            feed.Expire(Now + 13);
            Assert.Empty(feed.Messages);
        }

        /// <summary>
        /// Nejvýš <see cref="MessageFeed.MaxMessages"/> řádků; přebytečná nejstarší
        /// hláška zmizí hned (obrazovka se nezaplní při lavině hlášek).
        /// </summary>
        [Fact]
        public void TooManyMessages_OldestDropped()
        {
            var feed = new MessageFeed(maxMessages: 3);
            foreach (string text in new[] { "1", "2", "3", "4" })
            {
                feed.Add(Notice(NotificationKind.CommandRejected, text), Now);
            }

            Assert.Equal(new[] { "2", "3", "4" }, feed.Messages.Select(message => message.Text));
        }

        /// <summary>
        /// Hlášky pro efekty nad jednotkou (minutí, seslání) se jako text nezobrazují –
        /// v souboji by jich byly desítky za sekundu. Klikací je jen stavitel bez práce.
        /// </summary>
        [Fact]
        public void EffectNotifications_AreNotShown_OnlyIdleBuilderSelects()
        {
            var feed = new MessageFeed();

            Assert.False(feed.Add(new PlayerNotification(0, 0, NotificationKind.AttackEvaded, new EntityId(3), "Útok minul."), Now));
            Assert.False(feed.Add(new PlayerNotification(0, 0, NotificationKind.AbilityCast, new EntityId(3), "{0} seslána.", "Střela"), Now));
            Assert.Empty(feed.Messages);

            feed.Add(new PlayerNotification(0, 0, NotificationKind.AbilityCancelled, new EntityId(3), "Zrušeno."), Now);
            Assert.False(Assert.Single(feed.Messages).SelectsUnits);
        }

        /// <summary>
        /// Klik na hlášku vybere jen stavitele, kteří ještě žijí a patří hráči –
        /// mrtvý nebo cizí by ve výběru neměl co dělat.
        /// </summary>
        [Fact]
        public void LiveSubjects_OnlyLiveOwnUnits()
        {
            GameSession session = CreateSession();
            World world = session.World;
            Entity own = world.Entities.First(entity => entity.OwnerId == 0);
            Entity enemy = world.Entities.First(entity => entity.OwnerId == 1);
            var feed = new MessageFeed();
            feed.Add(IdleBuilder(own.Id.Value), Now);
            feed.Add(IdleBuilder(enemy.Id.Value), Now);
            feed.Add(IdleBuilder(999_999), Now);

            Assert.Equal(new[] { own.Id }, Assert.Single(feed.Messages).LiveSubjects(world, 0));
        }

        /// <summary>
        /// Relace sbírá hlášky MÍSTNÍHO hráče po každém kroku (hlášky simulace platí
        /// jen jeden krok a ve snímku jich může proběhnout víc) a předá je jednou.
        /// Cizí hlášky HUD nedostane – nepřítel by z nich vyčetl, co soupeř dělá.
        /// </summary>
        [Fact]
        public void Session_CollectsOnlyLocalPlayerNotifications_AcrossTicks()
        {
            GameSession session = CreateSession();
            World world = session.World;
            Entity mine = world.Entities.First(entity => entity.OwnerId == 0);
            Entity theirs = world.Entities.First(entity => entity.OwnerId == 1);
            int tick = world.CurrentTick;

            // Následovat nepřítele nejde – obě strany dostanou odmítnutí, každá v jiném kroku.
            session.Scheduler.Schedule(new FollowCommand(0, tick, mine.Id, theirs.Id));
            session.Scheduler.Schedule(new FollowCommand(1, tick, theirs.Id, mine.Id));
            session.Scheduler.Schedule(new FollowCommand(0, tick + 1, mine.Id, theirs.Id));
            session.RunTick();
            session.RunTick();

            List<PlayerNotification> taken = session.TakeLocalNotifications();
            List<PlayerNotification> rejections = taken.Where(n => n.Kind == NotificationKind.CommandRejected).ToList();
            Assert.Equal(2, rejections.Count);
            Assert.All(taken, n => Assert.Equal(0, n.PlayerId));
            Assert.Empty(session.TakeLocalNotifications());
        }
    }
}
