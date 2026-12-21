using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „zruš tuto stavbu“ (úkol 4.5, CLAUDE.md „Zrušení rozestavěné budovy“).
    /// Jen vlastník; hotovou budovu tímto příkazem zrušit nejde.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Stavba se určuje TYPEM a MÍSTEM (levý horní roh), ne ID budovy. Důvod je
    /// lockstep: hráč může kliknout na „zrušit“ u stavby, kterou stavitel teprve
    /// jde založit (budova ještě nemá ID), a příkaz se vykoná o pár kroků později –
    /// mezitím ji stavitel mohl zahájit. Podle stavu V KROKU VYKONÁNÍ:
    /// </para>
    /// <list type="bullet">
    /// <item>stavba je zahájená (základy nebo rozestavěná budova – suroviny byly
    /// odečtené) → vrátí se 50 % zaplacené ceny (dolů), budova zmizí a stavitelé
    /// zůstanou stát;</item>
    /// <item>stavitelé teprve jdou na místo → zastaví, nic se nevrací (nic nebylo
    /// odečteno) – jde jen o zrušení příkazu.</item>
    /// </list>
    /// <para>
    /// Odmítnutý příkaz (hotová budova, cizí stavba, nic na tom místě) pošle
    /// hráči hlášku <see cref="NotificationKind.CommandRejected"/>.
    /// </para>
    /// </remarks>
    public sealed class CancelBuildCommand : Command
    {
        /// <summary>Vytvoří příkaz ke zrušení stavby.</summary>
        /// <param name="playerId">Hráč, který příkaz vydal (musí být vlastníkem stavby).</param>
        /// <param name="tick">Krok, ve kterém se příkaz vykoná.</param>
        /// <param name="buildingTypeId">Typ stavěné budovy.</param>
        /// <param name="origin">Levý horní roh plochy stavby.</param>
        public CancelBuildCommand(int playerId, int tick, string buildingTypeId, TileCoord origin)
            : base(playerId, tick)
        {
            BuildingTypeId = buildingTypeId ?? string.Empty;
            Origin = origin;
        }

        /// <summary>Typ stavěné budovy.</summary>
        public string BuildingTypeId { get; }

        /// <summary>Levý horní roh plochy stavby.</summary>
        public TileCoord Origin { get; }

        /// <summary>
        /// Platný, když na místě je vlastní NEDOKONČENÁ stavba daného typu, nebo
        /// na něj jde vlastní stavitel založit stavbu.
        /// </summary>
        public override bool IsValid(World world)
        {
            return World.IsValidPlayer(PlayerId)
                && (ConstructionSystem.FindOwnSite(world, PlayerId, BuildingTypeId, Origin) != null
                    || ConstructionSystem.HasPlannedSite(world, PlayerId, BuildingTypeId, Origin));
        }

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            ConstructionSystem.Cancel(world, PlayerId, BuildingTypeId, Origin);
        }

        /// <summary>Odmítnutí oznámí hráči (stavba neexistuje, je hotová nebo cizí).</summary>
        internal override void OnRejected(World world)
        {
            if (World.IsValidPlayer(PlayerId))
            {
                world.Notify(PlayerId, NotificationKind.CommandRejected, BuildProblem.NoSite, "Stavbu nelze zrušit: {0}", BuildProblemText.Describe(BuildProblem.NoSite));
            }
        }
    }
}
