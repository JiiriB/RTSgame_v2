using System;
using System.Collections.Generic;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Hlášky pro místního hráče v levé části obrazovky (úkol 6.3), bez Godotu:
    /// přijímá hlášky ze simulace, překládá je, slučuje opakování a po čase je
    /// nechá zmizet. Uzel <c>Hud</c> je jen kreslí.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Hlášky jsou výstup kroku simulace (<see cref="World.Notifications"/>), ne stav –
    /// fronta zde je čistě lokální a nemá na simulaci vliv. Čas („teď“) dodává
    /// prezentace v reálných sekundách: hláška má zůstat na obrazovce stejně dlouho,
    /// ať hra běží jakoukoli rychlostí.
    /// </para>
    /// <para>
    /// Překlad: hláška nese českou šablonu a argumenty (<see cref="PlayerNotification.Template"/>).
    /// Přeloží se šablona i každý argument zvlášť (styl „gettext“ – klíčem je zdrojový
    /// text) a pak se složí. Funkci překladu dodává volající: v Godotu
    /// <c>TranslationServer.Translate</c>, v testech libovolná funkce. Bez načteného
    /// překladu vrací Godot klíč beze změny, takže se zobrazí čeština.
    /// </para>
    /// </remarks>
    public sealed class MessageFeed
    {
        /// <summary>Jak dlouho (s) hláška zůstane na obrazovce od posledního výskytu.</summary>
        public const double DefaultLifetimeSeconds = 8.0;

        /// <summary>Nejvýš tolik hlášek najednou; nejstarší přebytečná zmizí hned.</summary>
        public const int DefaultMaxMessages = 6;

        private readonly List<FeedMessage> messages = new List<FeedMessage>();
        private readonly Func<string, string> translate;

        /// <summary>
        /// Vytvoří frontu hlášek.
        /// </summary>
        /// <param name="translate">Překlad textu (klíč = český text); <c>null</c> = bez překladu.</param>
        /// <param name="lifetimeSeconds">Doba zobrazení hlášky.</param>
        /// <param name="maxMessages">Nejvyšší počet současně zobrazených hlášek.</param>
        public MessageFeed(Func<string, string>? translate = null, double lifetimeSeconds = DefaultLifetimeSeconds, int maxMessages = DefaultMaxMessages)
        {
            this.translate = translate ?? (text => text);
            LifetimeSeconds = lifetimeSeconds;
            MaxMessages = maxMessages;
        }

        /// <summary>Doba zobrazení hlášky (s).</summary>
        public double LifetimeSeconds { get; }

        /// <summary>Nejvyšší počet současně zobrazených hlášek.</summary>
        public int MaxMessages { get; }

        /// <summary>Zobrazené hlášky, nejstarší první (nejnovější je dole).</summary>
        public IReadOnlyList<FeedMessage> Messages => messages;

        /// <summary>
        /// Počítadlo změn – zvýší se při každé změně seznamu. Zobrazení podle něj
        /// pozná, že musí řádky přestavět (a nedělá to zbytečně každý snímek).
        /// </summary>
        public int Version { get; private set; }

        /// <summary>
        /// Zobrazuje se hláška tohoto druhu jako text? Ne: <see cref="NotificationKind.AttackEvaded"/>
        /// a <see cref="NotificationKind.AbilityCast"/> jsou podklad pro efekty nad jednotkou
        /// (úkol 5.2) – v souboji by jich byly desítky za sekundu.
        /// </summary>
        public static bool IsShown(NotificationKind kind) =>
            kind != NotificationKind.AttackEvaded && kind != NotificationKind.AbilityCast;

        /// <summary>
        /// Přeloží hlášku: šablonu i každý argument zvlášť, pak dosadí argumenty.
        /// </summary>
        public static string Translate(PlayerNotification notification, Func<string, string> translate)
        {
            var arguments = new string[notification.Arguments.Count];
            for (int i = 0; i < arguments.Length; i++)
            {
                arguments[i] = translate(notification.Arguments[i]);
            }

            return PlayerNotification.Format(translate(notification.Template), arguments);
        }

        /// <summary>
        /// Přidá hlášku ze simulace v čase <paramref name="now"/>. Stejná hláška (druh
        /// i text), která je ještě vidět, se nepřidá znovu – zvýší se její počet,
        /// prodlouží čas a přesune se dolů mezi nejnovější.
        /// </summary>
        /// <returns><c>true</c>, pokud se hláška zobrazí (není jen pro efekty).</returns>
        public bool Add(PlayerNotification notification, double now)
        {
            if (!IsShown(notification.Kind))
            {
                return false;
            }

            string text = Translate(notification, translate);
            double expiresAt = now + LifetimeSeconds;
            for (int i = 0; i < messages.Count; i++)
            {
                FeedMessage existing = messages[i];
                if (existing.Kind == notification.Kind && existing.Text == text)
                {
                    existing.Repeat(notification.Subject, expiresAt);
                    messages.RemoveAt(i);
                    messages.Add(existing);
                    Version++;
                    return true;
                }
            }

            var message = new FeedMessage(notification.Kind, text, expiresAt);
            message.AddSubject(notification.Subject);
            messages.Add(message);
            while (messages.Count > MaxMessages)
            {
                messages.RemoveAt(0);
            }

            Version++;
            return true;
        }

        /// <summary>Odstraní hlášky, jejichž čas vypršel.</summary>
        public void Expire(double now)
        {
            int removed = messages.RemoveAll(message => message.ExpiresAt <= now);
            if (removed > 0)
            {
                Version++;
            }
        }
    }
}
