using System.Collections.Generic;
using Rts.Sim.Core;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Typ ložiska suroviny z <c>data/deposits.json</c>: jakou surovinu obsahuje
    /// a co z něj stavitel nese, kolik dlaždic zabírá, kolik suroviny má
    /// na začátku, na jakém terénu smí ležet, kolik stavitelů u něj může těžit
    /// a co se stane po vyčerpání (CLAUDE.md, „Ložiska surovin“ a „Ekonomika“).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ložisko je obdélník <see cref="Width"/> × <see cref="Height"/> dlaždic,
    /// jehož levý horní roh určuje mapa. Všechny jeho dlaždice blokují pohyb
    /// pozemních, vodních i hybridních jednotek (ne letců).
    /// </para>
    /// <para>
    /// <see cref="ResourceId"/> a <see cref="Yields"/> jsou v prototypu stejné.
    /// Rozdělení je příprava na zpracování oceli a dračího skla (úkol E.2):
    /// ložisko „obsahuje“ železo (hledání dalšího ložiska stejné suroviny),
    /// ale stavitel nese rudu – změna dat, ne kódu.
    /// </para>
    /// </remarks>
    public sealed class DepositTypeDef
    {
        /// <summary>Nejdelší strana ložiska v dlaždicích (pojistka proti překlepu v datech).</summary>
        public const int MaxSideTiles = 8;

        /// <summary>Hodnoty pole <c>on_depleted</c> v JSON.</summary>
        private static readonly KeyValuePair<string, DepositDepletion>[] DepletionOptions =
        {
            new KeyValuePair<string, DepositDepletion>("remove", DepositDepletion.Remove),
            new KeyValuePair<string, DepositDepletion>("remain", DepositDepletion.Remain),
        };

        /// <summary>
        /// Největší násobič rychlosti těžby (10×) – pojistka proti překlepu
        /// („80“ místo „4/5“).
        /// </summary>
        private static readonly Fix MaxGatherMultiplier = Fix.FromInt(10);

        /// <summary>Id typu (snake_case), např. <c>tree</c>. Používá ho soubor mapy.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// Id suroviny z <c>resources.json</c>, kterou ložisko obsahuje. Podle ní
        /// stavitel hledá další ložisko „stejné suroviny“ a podle ní se počítá
        /// férovost startů.
        /// </summary>
        public string ResourceId { get; init; } = string.Empty;

        /// <summary>Id suroviny, kterou stavitel z ložiska NESE (pole <c>yields</c>).</summary>
        public string Yields { get; init; } = string.Empty;

        /// <summary>Šířka v dlaždicích (osa X).</summary>
        public int Width { get; init; } = 1;

        /// <summary>Výška v dlaždicích (osa Y).</summary>
        public int Height { get; init; } = 1;

        /// <summary>Výchozí počáteční zásoba suroviny (mapa ji může přepsat).</summary>
        public int Amount { get; init; }

        /// <summary>Chování po vyčerpání.</summary>
        public DepositDepletion OnDepleted { get; init; }

        /// <summary>
        /// True pro TRVALÉ ložisko, které po vyčerpání zůstane a dál blokuje
        /// (<c>on_depleted: remain</c>, v prototypu ložiska 3×3). Pravidlo C
        /// (šířka průchodů) počítá jako překážku jen trvalá ložiska.
        /// </summary>
        public bool IsPermanent => OnDepleted == DepositDepletion.Remain;

        /// <summary>
        /// Id typů terénu (z <c>movement.json</c>), na kterých ložisko smí ležet.
        /// Platí pro KAŽDOU jeho dlaždici; validace mapy jiný terén odmítne.
        /// </summary>
        public IReadOnlyList<string> AllowedTerrain { get; init; } = System.Array.Empty<string>();

        /// <summary>Kolik stavitelů může u ložiska těžit současně (1×1 → 1, 2×2 → 3, 3×3 → 5).</summary>
        public int MaxWorkers { get; init; } = 1;

        /// <summary>
        /// Násobič rychlosti těžby stavitele (<c>gather_rate</c>) u tohoto ložiska,
        /// např. 4/5 pro dřevo. Zlomek v pevné řádové čárce – žádný float.
        /// </summary>
        public Fix GatherMultiplier { get; init; } = Fix.One;

        /// <summary>
        /// Počet dlaždic, které s ložiskem sousedí (i přes roh): obvod obdélníku
        /// o jednu dlaždici větší. Víc stavitelů, než je sousedních dlaždic,
        /// by se k ložisku nevešlo – horní mez pro <see cref="MaxWorkers"/>.
        /// </summary>
        public int NeighbourTileCount => (2 * (Width + Height)) + 4;

        /// <summary>
        /// Vzhled ložiska – údaj JEN pro prezentaci (zástupný tvar a barva, úkol 6.1).
        /// Nepovinný: bez něj má ložisko prázdný <see cref="VisualDef"/> a prezentace
        /// použije výchozí kvádr.
        /// </summary>
        public VisualDef Visual { get; init; } = new VisualDef();

        /// <summary>True, pokud ložisko smí ležet na terénu s id <paramref name="terrainId"/>.</summary>
        public bool AllowsTerrain(string terrainId)
        {
            foreach (string allowed in AllowedTerrain)
            {
                if (string.Equals(allowed, terrainId, System.StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Přečte jeden typ ze seznamu <c>deposit_types</c>.</summary>
        internal static DepositTypeDef Parse(JsonObjectReader reader)
        {
            JsonObjectReader? size = reader.ReadObject("size");
            int width = size?.ReadInt("width", 1, MaxSideTiles) ?? 1;
            int height = size?.ReadInt("height", 1, MaxSideTiles) ?? 1;
            var type = new DepositTypeDef
            {
                Id = reader.ReadId("id"),
                Name = reader.ReadString("name"),
                ResourceId = reader.ReadId("resource"),
                Yields = reader.ReadId("yields"),
                Width = width,
                Height = height,
                Amount = reader.ReadInt("amount", 1, DataLimits.MaxResourceAmount),
                OnDepleted = reader.ReadEnum("on_depleted", DepletionOptions),
                AllowedTerrain = reader.ReadIdList("allowed_terrain"),

                // Horní mez = počet sousedních dlaždic (víc stavitelů se k ložisku nevejde).
                MaxWorkers = reader.ReadInt("max_workers", 1, (2 * (width + height)) + 4),
                GatherMultiplier = reader.ReadFix("gather_multiplier", Fix.FromFraction(1, Fix.Scale), MaxGatherMultiplier),
                Visual = ReadVisual(reader),
            };

            if (type.AllowedTerrain.Count == 0 && reader.Has("allowed_terrain"))
            {
                reader.AddError("allowed_terrain", "seznam povoleného terénu nesmí být prázdný.");
            }

            size?.EnsureNoUnknownKeys();
            reader.EnsureNoUnknownKeys();
            return type;
        }

        /// <summary>Přečte nepovinný objekt <c>visual</c> (jako u jednotek a budov).</summary>
        private static VisualDef ReadVisual(JsonObjectReader reader)
        {
            JsonObjectReader? visual = reader.ReadObject("visual");
            return visual == null ? new VisualDef() : VisualDef.Parse(visual);
        }
    }
}
