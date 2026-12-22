using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Bod shromáždění vybrané vlastní budovy pro zobrazení (úkol 6.4): druh, místo,
    /// velikost cíle a jeho název.
    /// </summary>
    /// <remarks>
    /// Místo bere ze simulace (<see cref="Building.RallyPoint"/>), která ho u jednotky
    /// v mlze nechává na posledním známém místě – zobrazení tak neprozradí, kde
    /// nepřítel doopravdy je. Bod ukazujeme jen u VLASTNÍ budovy.
    /// </remarks>
    public sealed class RallyPointInfo
    {
        /// <summary>Druh bodu.</summary>
        public RallyKind Kind { get; init; }

        /// <summary>Místo podle simulace.</summary>
        public FixVec2 Point { get; init; }

        /// <summary>Jednotka, kterou pohled právě vidí – zobrazení ji sleduje plynule; jinak neplatné id.</summary>
        public EntityId VisibleUnit { get; init; }

        /// <summary>Poloměr cíle v dlaždicích (0 = bod na zemi).</summary>
        public float TargetRadius { get; init; }

        /// <summary>Název cíle (prázdný u bodu na zemi).</summary>
        public string TargetName { get; init; } = string.Empty;

        /// <summary>Popíše bod budovy, nebo vrátí null (cizí budova, žádný bod).</summary>
        public static RallyPointInfo? Of(World world, ViewerPerspective viewer, EntityId buildingId)
        {
            if (!world.TryGetBuilding(buildingId, out Building? building) || building.OwnerId != viewer.LocalPlayerId || !building.HasRallyPoint)
            {
                return null;
            }

            int team = world.TeamOf(building.OwnerId);
            if (world.TryGetEntity(building.RallyTargetId, out Entity? unit))
            {
                return new RallyPointInfo
                {
                    Kind = world.AreAllies(building.OwnerId, unit.OwnerId) ? RallyKind.Friendly : RallyKind.Enemy,
                    Point = building.RallyPoint,
                    VisibleUnit = viewer.IsUnitVisible(world, unit) ? unit.Id : EntityId.None,
                    TargetRadius = PositionInterpolator.ToFloat(unit.CollisionRadius),
                    TargetName = unit.UnitType?.Name ?? string.Empty,
                };
            }

            // Budova a ložisko podle ZNALOSTI týmu: co tým nezná (zmizelo), je už jen bod na zemi.
            bool onDeposit = building.RallyDepositId.IsValid;
            KnownObject? known = world.Fog.GetKnowledge(team).Find(onDeposit ? building.RallyDepositId : building.RallyTargetId);
            if (known == null)
            {
                return new RallyPointInfo { Kind = RallyKind.Ground, Point = building.RallyPoint };
            }

            return new RallyPointInfo
            {
                Kind = onDeposit ? RallyKind.Deposit : RallyKind.Enemy,
                Point = building.RallyPoint,
                TargetRadius = System.Math.Max(known.Width, known.Height) / 2f,
                TargetName = known.DepositType?.Name ?? known.BuildingType?.Name ?? string.Empty,
            };
        }

        /// <summary>Barva značky: zem bílá, ložisko žlutá, nepřítel červená, spřátelená jednotka tyrkysová.</summary>
        public static RgbColor ColorOf(RallyKind kind) => kind switch
        {
            RallyKind.Deposit => new RgbColor(1f, 0.85f, 0.2f),
            RallyKind.Enemy => new RgbColor(1f, 0.2f, 0.15f),
            RallyKind.Friendly => new RgbColor(0.2f, 0.95f, 0.95f),
            _ => new RgbColor(1f, 1f, 1f),
        };

        /// <summary>
        /// Šablona textu do panelu (<c>{0}</c> = název cíle) – barvu sama o sobě
        /// nerozezná každý hráč.
        /// </summary>
        public static string TextOf(RallyKind kind) => kind switch
        {
            RallyKind.Deposit => "Shromáždění: těžit – {0}",
            RallyKind.Enemy => "Shromáždění: útok – {0}",
            RallyKind.Friendly => "Shromáždění: následovat – {0}",
            _ => "Shromáždění: místo na zemi",
        };
    }
}
