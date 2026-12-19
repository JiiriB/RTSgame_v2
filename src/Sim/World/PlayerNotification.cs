using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Hláška pro hráče vzniklá v jednom kroku simulace (úkol 4.3), např.
    /// „Stavba nebyla zahájena: na místě stavby stojí nepřítel“.
    /// </summary>
    /// <remarks>
    /// Hlášky jsou VÝSTUP simulace, ne její stav: nejsou v hashi ani ve
    /// snapshotu a simulace je nikdy nečte. Proto nemohou způsobit desync –
    /// na všech počítačích ale vzniknou stejné, protože vznikají z deterministického
    /// stavu. Prezentace je po každém kroku přečte z <see cref="World.Notifications"/>
    /// a zobrazí jen hlášky svého hráče.
    /// </remarks>
    public sealed class PlayerNotification
    {
        /// <summary>Vytvoří hlášku.</summary>
        public PlayerNotification(int playerId, int tick, NotificationKind kind, BuildProblem problem, string message)
        {
            PlayerId = playerId;
            Tick = tick;
            Kind = kind;
            Problem = problem;
            Message = message;
        }

        /// <summary>Vytvoří hlášku o výrobě (úkol 4.4) s důvodem <paramref name="problem"/>.</summary>
        public PlayerNotification(int playerId, int tick, NotificationKind kind, ProductionProblem problem, string message)
            : this(playerId, tick, kind, BuildProblem.None, message)
        {
            ProductionProblem = problem;
        }

        /// <summary>Vytvoří hlášku týkající se jednotky <paramref name="subject"/> (úkol 5.2 – efekt „minul“, seslání).</summary>
        public PlayerNotification(int playerId, int tick, NotificationKind kind, EntityId subject, string message)
            : this(playerId, tick, kind, BuildProblem.None, message)
        {
            Subject = subject;
        }

        /// <summary>Jednotka, které se hláška týká (prezentace nad ní zobrazí efekt), jinak <see cref="EntityId.None"/>.</summary>
        public EntityId Subject { get; }

        /// <summary>Hráč, kterému hláška patří.</summary>
        public int PlayerId { get; }

        /// <summary>Krok, ve kterém hláška vznikla.</summary>
        public int Tick { get; }

        /// <summary>Druh hlášky.</summary>
        public NotificationKind Kind { get; }

        /// <summary>Důvod (u stavby), jinak <see cref="BuildProblem.None"/>.</summary>
        public BuildProblem Problem { get; }

        /// <summary>Důvod (u výroby, úkol 4.4), jinak <see cref="GameWorld.ProductionProblem.None"/>.</summary>
        public ProductionProblem ProductionProblem { get; }

        /// <summary>Text pro hráče.</summary>
        public string Message { get; }

        /// <inheritdoc/>
        public override string ToString() => "hráč " + PlayerId + ", krok " + Tick + ": " + Message;
    }
}
