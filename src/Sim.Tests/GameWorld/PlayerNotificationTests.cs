using System;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Xunit;

namespace Rts.Sim.Tests.GameWorld
{
    /// <summary>
    /// Testy hlášky pro hráče (<see cref="PlayerNotification"/>) – rozklad textu
    /// na šablonu a argumenty kvůli překladům (úkol 6.3).
    /// </summary>
    public class PlayerNotificationTests
    {
        /// <summary>
        /// Šablona s dosazenými argumenty dá stejný český text jako dřív skládaná věta.
        /// Důležité: prezentace bez překladu zobrazuje právě tento text, a existující
        /// testy simulace kontrolují <see cref="PlayerNotification.Message"/>.
        /// </summary>
        [Fact]
        public void Message_IsTemplateWithArguments()
        {
            var notice = new PlayerNotification(0, 5, NotificationKind.BuildCompleted, BuildProblem.None, "Stavba dokončena: {0}.", "Kasárna");

            Assert.Equal("Stavba dokončena: {0}.", notice.Template);
            Assert.Equal(new[] { "Kasárna" }, notice.Arguments);
            Assert.Equal("Stavba dokončena: Kasárna.", notice.Message);
        }

        /// <summary>
        /// Hláška bez argumentů: text = šablona beze změny (i se složenou závorkou –
        /// <see cref="string.Format(string, object[])"/> by na ní jinak spadl).
        /// </summary>
        [Fact]
        public void Message_WithoutArguments_IsTemplateUnchanged()
        {
            var notice = new PlayerNotification(1, 0, NotificationKind.NothingToGather, new EntityId(7), "Text se {závorkou}.");

            Assert.Empty(notice.Arguments);
            Assert.Equal("Text se {závorkou}.", notice.Message);
            Assert.Equal(new EntityId(7), notice.Subject);
        }

        /// <summary>Víc argumentů se dosadí podle pořadí (<c>{0}</c>, <c>{1}</c>).</summary>
        [Fact]
        public void Message_MultipleArguments_InOrder()
        {
            Assert.Equal(
                "Magická střela nebyla seslána: málo many",
                PlayerNotification.Format("{0} nebyla seslána: {1}", new[] { "Magická střela", "málo many" }));
            Assert.Throws<FormatException>(() => PlayerNotification.Format("{1}", new[] { "jen jeden" }));
        }
    }
}
