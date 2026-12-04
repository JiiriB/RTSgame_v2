using System.Collections.Generic;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Typ ložiska suroviny z <c>data/deposits.json</c>: jakou surovinu dává,
    /// kolik dlaždic zabírá, kolik suroviny má na začátku a co se stane po vyčerpání.
    /// Hodnoty jsou PROVIZORNÍ (zástupná data prototypu).
    /// </summary>
    /// <remarks>
    /// Ložisko je obdélník <see cref="Width"/> × <see cref="Height"/> dlaždic,
    /// jehož levý horní roh určuje mapa. Všechny jeho dlaždice blokují pohyb
    /// pozemních, vodních i hybridních jednotek (ne letců).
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

        /// <summary>Id typu (snake_case), např. <c>tree</c>. Používá ho soubor mapy.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Id suroviny z <c>resources.json</c>.</summary>
        public string ResourceId { get; init; } = string.Empty;

        /// <summary>Šířka v dlaždicích (osa X).</summary>
        public int Width { get; init; } = 1;

        /// <summary>Výška v dlaždicích (osa Y).</summary>
        public int Height { get; init; } = 1;

        /// <summary>Počáteční zásoba suroviny.</summary>
        public int Amount { get; init; }

        /// <summary>Chování po vyčerpání.</summary>
        public DepositDepletion OnDepleted { get; init; }

        /// <summary>Přečte jeden typ ze seznamu <c>deposit_types</c>.</summary>
        internal static DepositTypeDef Parse(JsonObjectReader reader)
        {
            JsonObjectReader? size = reader.ReadObject("size");
            var type = new DepositTypeDef
            {
                Id = reader.ReadId("id"),
                Name = reader.ReadString("name"),
                ResourceId = reader.ReadId("resource"),
                Width = size?.ReadInt("width", 1, MaxSideTiles) ?? 1,
                Height = size?.ReadInt("height", 1, MaxSideTiles) ?? 1,
                Amount = reader.ReadInt("amount", 1, DataLimits.MaxResourceAmount),
                OnDepleted = reader.ReadEnum("on_depleted", DepletionOptions),
            };

            if (size == null)
            {
                reader.AddError("size", "chybí velikost ložiska.");
            }

            size?.EnsureNoUnknownKeys();
            reader.EnsureNoUnknownKeys();
            return type;
        }
    }
}
