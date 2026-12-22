using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Údaje vybrané budovy pro spodní panel (úkol 6.4): životy, stav stavby,
    /// u vlastní hotové budovy fronta výroby a tlačítka výroby.
    /// </summary>
    public sealed class BuildingPanelInfo
    {
        /// <summary>Budova.</summary>
        public EntityId Id { get; init; }

        /// <summary>Vlastník.</summary>
        public int OwnerId { get; init; }

        /// <summary>Název typu (klíč překladu).</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Zástupný portrét.</summary>
        public Portrait Portrait { get; init; }

        /// <summary>Je budova místního hráče? (Jen pak fronta a tlačítka.)</summary>
        public bool IsOwn { get; init; }

        /// <summary>Bod shromáždění (jen vlastní budova, která ho má), jinak null.</summary>
        public RallyPointInfo? Rally { get; init; }

        /// <summary>
        /// Zná tým aktuální stav budovy? Nepřátelská budova v mlze = jen naposledy
        /// viděný stav ze znalosti týmu: panel ukáže název, ne životy ani průběh.
        /// </summary>
        public bool IsLive { get; init; }

        /// <summary>Stav stavby (platný jen u <see cref="IsLive"/>).</summary>
        public BuildingState State { get; init; }

        /// <summary>Průběh stavby v procentech.</summary>
        public int ConstructionPercent { get; init; }

        /// <summary>Životy (0 u základů – ty napadnout nejde).</summary>
        public int Hp { get; init; }

        /// <summary>Aktuální maximum životů (u rozestavěné budovy roste s prací).</summary>
        public int MaxHp { get; init; }

        /// <summary>Hodnota brnění.</summary>
        public int Armor { get; init; }

        /// <summary>Název typu brnění (klíč překladu).</summary>
        public string ArmorTypeName { get; init; } = string.Empty;

        /// <summary>Fronta výroby (prázdná u cizí nebo nedokončené budovy).</summary>
        public IReadOnlyList<QueueSlotInfo> Queue { get; init; } = new List<QueueSlotInfo>();

        /// <summary>Nejvyšší délka fronty (pravidlo zápasu) – počet slotů v panelu.</summary>
        public int QueueLimit { get; init; }

        /// <summary>Proč hotová jednotka čeká v budově (<see cref="ProductionHold.None"/> = nečeká).</summary>
        public ProductionHold Hold { get; init; }

        /// <summary>Tlačítka výroby (prázdná u cizí, nedokončené nebo nic nevyrábějící budovy).</summary>
        public IReadOnlyList<ProduceOption> Options { get; init; } = new List<ProduceOption>();
    }
}
