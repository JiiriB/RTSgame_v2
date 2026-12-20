using System.Collections.Generic;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Sestaví seznam budov a ložisek ke kreslení z pohledu týmu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// S mlhou se kreslí ZNALOST týmu (<see cref="TeamKnowledge.Objects"/>), ne skutečnost:
    /// zničenou nepřátelskou budovu v mlze tým pořád „vidí“, vykácený strom také,
    /// dokud místo znovu neuvidí. Prezentace tak hráči nic neprozradí – je to stejná
    /// informace, kterou má hledání cesty jeho jednotek.
    /// </para>
    /// <para>
    /// Průběh stavby znalost neukládá. Vlastní a spojenecké budovy i budovy v dohledu
    /// proto čteme ze skutečné budovy (tým je vidí), nepřátelskou budovu v mlze
    /// kreslíme jako hotovou.
    /// </para>
    /// </remarks>
    public static class StaticObjectCollector
    {
        /// <summary>Procenta: hotovo.</summary>
        private const int FullPercent = 100;

        /// <summary>
        /// Vyplní <paramref name="target"/> budovami a ložisky, které má pohled ukázat.
        /// </summary>
        public static void Collect(World world, ViewerPerspective viewer, List<StaticObjectInfo> target)
        {
            target.Clear();
            if (viewer.ShowsEverything)
            {
                CollectReal(world, target);
                return;
            }

            foreach (KnownObject known in world.Fog.GetKnowledge(viewer.FogTeam).Objects)
            {
                if (known.Kind == KnownObjectKind.Deposit)
                {
                    if (known.DepositType != null)
                    {
                        target.Add(new StaticObjectInfo(known.Id, known.Kind, known.Origin, known.Width, known.Height, known.DepositType.Visual, KnownObject.NoOwner, BuildingState.Complete, FullPercent, known.Amount <= 0));
                    }

                    continue;
                }

                if (known.BuildingType == null)
                {
                    continue;
                }

                // Aktuální stav ukážeme jen u budovy, kterou tým zná „naživo“
                // (vlastní, spojenecká, nebo nepřátelská v dohledu).
                BuildingState state = BuildingState.Complete;
                int progress = FullPercent;
                if (world.TryGetBuilding(known.Id, out Building? real)
                    && (world.TeamOf(real.OwnerId) == viewer.FogTeam
                        || world.Fog.GetVisibility(viewer.FogTeam, real.ViewTile) == TileVisibility.Visible))
                {
                    state = real.State;
                    progress = ProgressPercent(real);
                }

                target.Add(new StaticObjectInfo(known.Id, known.Kind, known.Origin, known.Width, known.Height, known.BuildingType.Visual, known.OwnerId, state, progress, false));
            }
        }

        /// <summary>
        /// Je objekt na obrazovce vidět? Na neprozkoumaném místě (mlha 0) se nekreslí
        /// – a proto na něj nejde ani kliknout (rozhodnuto 12/2026: ovládání nesmí
        /// dovolit příkaz na objekt, který hráč nevidí). Kreslení i ovládání se ptají
        /// TADY, aby se pravidlo nemohlo rozejít.
        /// </summary>
        /// <param name="info">Objekt.</param>
        /// <param name="fog">Mlha (bajt na dlaždici, <see cref="TerrainImages.FillFog"/>); prázdné pole = bez mlhy.</param>
        /// <param name="mapWidth">Šířka mapy.</param>
        public static bool IsShown(StaticObjectInfo info, byte[] fog, int mapWidth)
        {
            TileCoord center = info.CenterTile;
            return fog.Length == 0 || fog[(center.Y * mapWidth) + center.X] != TerrainImages.FogUnexplored;
        }

        /// <summary>Skutečný stav bez mlhy (pozorovatel, ladění).</summary>
        private static void CollectReal(World world, List<StaticObjectInfo> target)
        {
            foreach (ResourceDeposit deposit in world.Deposits)
            {
                target.Add(new StaticObjectInfo(deposit.Id, KnownObjectKind.Deposit, deposit.Origin, deposit.Width, deposit.Height, deposit.Type.Visual, KnownObject.NoOwner, BuildingState.Complete, FullPercent, deposit.IsDepleted));
            }

            foreach (Building building in world.Buildings)
            {
                target.Add(new StaticObjectInfo(building.Id, KnownObjectKind.Building, building.Origin, building.Width, building.Height, building.Type.Visual, building.OwnerId, building.State, ProgressPercent(building), false));
            }
        }

        /// <summary>Průběh stavby v procentech (celočíselně, zaokrouhleno dolů).</summary>
        private static int ProgressPercent(Building building)
        {
            if (building.IsComplete || building.RequiredWork <= 0)
            {
                return FullPercent;
            }

            return (int)((long)building.BuildProgress * FullPercent / building.RequiredWork);
        }
    }
}
