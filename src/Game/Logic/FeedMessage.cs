using System.Collections.Generic;
using System.Globalization;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Jedna zobrazená hláška v levé části obrazovky (úkol 6.3). Stejné hlášky
    /// jdoucí po sobě se slučují (<see cref="Count"/>), aby pět stavitelů bez práce
    /// nezaplnilo obrazovku pěti stejnými řádky.
    /// </summary>
    public sealed class FeedMessage
    {
        private readonly List<EntityId> subjects = new List<EntityId>();

        /// <summary>Vytvoří hlášku s již přeloženým textem.</summary>
        public FeedMessage(NotificationKind kind, string text, double expiresAt)
        {
            Kind = kind;
            Text = text;
            ExpiresAt = expiresAt;
            Count = 1;
        }

        /// <summary>Druh hlášky ze simulace.</summary>
        public NotificationKind Kind { get; }

        /// <summary>Přeložený text (bez počtu opakování).</summary>
        public string Text { get; }

        /// <summary>Kolikrát hláška přišla (sloučené opakování).</summary>
        public int Count { get; private set; }

        /// <summary>Čas (s, hodiny prezentace), kdy hláška zmizí.</summary>
        public double ExpiresAt { get; private set; }

        /// <summary>
        /// Jednotky, kterých se hláška týká (např. stavitelé bez práce) – klik na hlášku
        /// je vybere. Bez duplicit, v pořadí příchodu.
        /// </summary>
        public IReadOnlyList<EntityId> Subjects => subjects;

        /// <summary>
        /// Jde hlášku kliknutím „otevřít“ (vybrat jednotky)? Zatím jen „Stavitel nemá
        /// co těžit“ – zadání 6.3.
        /// </summary>
        public bool SelectsUnits => subjects.Count > 0
            && (Kind == NotificationKind.NothingToGather || Kind == NotificationKind.NothingToGatherNoStorage);

        /// <summary>Text k zobrazení: při opakování s počtem, např. „Stavitel nemá co těžit. (×3)“.</summary>
        public string DisplayText => Count > 1 ? Text + " (×" + Count.ToString(CultureInfo.InvariantCulture) + ")" : Text;

        /// <summary>
        /// Jednotky k výběru po kliknutí: jen ty z <see cref="Subjects"/>, které ještě
        /// žijí a patří hráči <paramref name="playerId"/> (stavitel mezitím mohl padnout).
        /// </summary>
        public List<EntityId> LiveSubjects(World world, int playerId)
        {
            var alive = new List<EntityId>(subjects.Count);
            foreach (EntityId id in subjects)
            {
                if (world.TryGetEntity(id, out Entity? unit) && unit.OwnerId == playerId)
                {
                    alive.Add(id);
                }
            }

            return alive;
        }

        /// <summary>Započte další výskyt stejné hlášky: počet, jednotku a nový čas zmizení.</summary>
        internal void Repeat(EntityId subject, double expiresAt)
        {
            Count++;
            AddSubject(subject);
            ExpiresAt = expiresAt;
        }

        /// <summary>Přidá jednotku, které se hláška týká (neplatné ID a duplicity se přeskočí).</summary>
        internal void AddSubject(EntityId subject)
        {
            if (subject.IsValid && !subjects.Contains(subject))
            {
                subjects.Add(subject);
            }
        }
    }
}
