using System;
using System.Collections.Generic;
using System.Globalization;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Hláška pro hráče vzniklá v jednom kroku simulace (úkol 4.3), např.
    /// „Stavba nebyla zahájena: na místě stavby stojí nepřítel“.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Hlášky jsou VÝSTUP simulace, ne její stav: nejsou v hashi ani ve
    /// snapshotu a simulace je nikdy nečte. Proto nemohou způsobit desync –
    /// na všech počítačích ale vzniknou stejné, protože vznikají z deterministického
    /// stavu. Prezentace je po každém kroku přečte z <see cref="World.Notifications"/>
    /// a zobrazí jen hlášky svého hráče.
    /// </para>
    /// <para>
    /// Text je rozložený na <see cref="Template"/> a <see cref="Arguments"/> kvůli
    /// překladům (úkol 6.3 / 6.7). Je to přístup „gettext“: klíčem překladu je
    /// český zdrojový text. Prezentace přeloží zvlášť šablonu („Stavba dokončena: {0}.“)
    /// a zvlášť každý argument („Kasárna“) – hotovou větu by přeložit nešlo, slovník
    /// by musel znát každou kombinaci. Simulace sama nic nepřekládá (je bez Godotu).
    /// </para>
    /// </remarks>
    public sealed class PlayerNotification
    {
        /// <summary>Žádné argumenty šablony.</summary>
        private static readonly string[] NoArguments = Array.Empty<string>();

        /// <summary>Vytvoří hlášku o stavbě s důvodem <paramref name="problem"/>.</summary>
        public PlayerNotification(int playerId, int tick, NotificationKind kind, BuildProblem problem, string template, params string[] arguments)
            : this(playerId, tick, kind, problem, ProductionProblem.None, EntityId.None, template, arguments)
        {
        }

        /// <summary>Vytvoří hlášku o výrobě (úkol 4.4) s důvodem <paramref name="problem"/>.</summary>
        public PlayerNotification(int playerId, int tick, NotificationKind kind, ProductionProblem problem, string template, params string[] arguments)
            : this(playerId, tick, kind, BuildProblem.None, problem, EntityId.None, template, arguments)
        {
        }

        /// <summary>Vytvoří hlášku týkající se jednotky <paramref name="subject"/> (úkol 5.2 – efekt „minul“, seslání; 6.3 – stavitel bez práce).</summary>
        public PlayerNotification(int playerId, int tick, NotificationKind kind, EntityId subject, string template, params string[] arguments)
            : this(playerId, tick, kind, BuildProblem.None, ProductionProblem.None, subject, template, arguments)
        {
        }

        /// <summary>Společný konstruktor – všechna pole.</summary>
        private PlayerNotification(
            int playerId,
            int tick,
            NotificationKind kind,
            BuildProblem problem,
            ProductionProblem productionProblem,
            EntityId subject,
            string template,
            string[]? arguments)
        {
            PlayerId = playerId;
            Tick = tick;
            Kind = kind;
            Problem = problem;
            ProductionProblem = productionProblem;
            Subject = subject;
            Template = template;
            Arguments = arguments ?? NoArguments;
            Message = Format(template, Arguments);
        }

        /// <summary>Jednotka, které se hláška týká (prezentace nad ní zobrazí efekt / vybere ji), jinak <see cref="EntityId.None"/>.</summary>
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

        /// <summary>
        /// Česká šablona textu – klíč překladu, např. „Stavba dokončena: {0}.“
        /// Místa <c>{0}</c>, <c>{1}</c>… nahradí <see cref="Arguments"/>.
        /// </summary>
        public string Template { get; }

        /// <summary>
        /// Argumenty šablony: názvy z dat, popisy důvodů (pevné texty – také klíče
        /// překladu) nebo čísla. Nikdy null.
        /// </summary>
        public IReadOnlyList<string> Arguments { get; }

        /// <summary>Hotový český text pro hráče (šablona s dosazenými argumenty, bez překladu).</summary>
        public string Message { get; }

        /// <summary>
        /// Dosadí argumenty do šablony (<see cref="string.Format(IFormatProvider, string, object[])"/>
        /// s invariantní kulturou). Bez argumentů vrátí šablonu beze změny – v šabloně
        /// bez argumentů se tak smí objevit i složená závorka.
        /// </summary>
        public static string Format(string template, IReadOnlyList<string> arguments)
        {
            if (arguments.Count == 0)
            {
                return template;
            }

            var values = new object[arguments.Count];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = arguments[i];
            }

            return string.Format(CultureInfo.InvariantCulture, template, values);
        }

        /// <inheritdoc/>
        public override string ToString() => "hráč " + PlayerId + ", krok " + Tick + ": " + Message;
    }
}
