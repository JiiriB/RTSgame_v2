using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Co má hráč vybrané (úkol 6.2): skupina vlastních jednotek, NEBO jedna budova,
    /// NEBO jedna cizí jednotka (jen k prohlédnutí – rozkazy jí dát nejde).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Výběr je čistě LOKÁLNÍ stav prezentace – není v simulaci, v hashi ani v uložené
    /// hře, ostatní hráči ho nevidí. Do simulace se dostane až jako seznam id
    /// v Commandu. Proto se ukládají jen <see cref="EntityId"/>, ne objekty: jednotka
    /// mezitím může zemřít a výběr ji při <see cref="Prune"/> zapomene.
    /// </para>
    /// <para>
    /// Pořadí jednotek ve výběru = pořadí přidání (seznam, ne množina) – HUD (6.4)
    /// je tak zobrazí stabilně. Simulaci pořadí v příkazu nezajímá (seřadí si je).
    /// </para>
    /// </remarks>
    public sealed class Selection
    {
        private readonly List<EntityId> units = new List<EntityId>();

        /// <summary>Druh výběru.</summary>
        public SelectionKind Kind { get; private set; }

        /// <summary>Vybrané vlastní jednotky (<see cref="SelectionKind.OwnUnits"/>).</summary>
        public IReadOnlyList<EntityId> Units => units;

        /// <summary>Vybraný jednotlivý objekt (budova nebo cizí jednotka), jinak neplatné id.</summary>
        public EntityId Single { get; private set; }

        /// <summary>Je něco vybráno?</summary>
        public bool IsEmpty => Kind == SelectionKind.None;

        /// <summary>Patří id k výběru (jednotky i jednotlivý objekt)?</summary>
        public bool Contains(EntityId id) => units.Contains(id) || (Single.IsValid && Single == id);

        /// <summary>Zruší výběr.</summary>
        public void Clear()
        {
            units.Clear();
            Single = default;
            Kind = SelectionKind.None;
        }

        /// <summary>Vybere vlastní jednotky (nahradí dosavadní výběr).</summary>
        public void SetUnits(IEnumerable<EntityId> ids)
        {
            Clear();
            foreach (EntityId id in ids)
            {
                if (!units.Contains(id))
                {
                    units.Add(id);
                }
            }

            Kind = units.Count > 0 ? SelectionKind.OwnUnits : SelectionKind.None;
        }

        /// <summary>
        /// Přidá vlastní jednotky k výběru (Shift + obdélník). Byla-li vybraná budova
        /// nebo cizí jednotka, nahradí ji – míchat druhy výběru nejde.
        /// </summary>
        public void AddUnits(IEnumerable<EntityId> ids)
        {
            if (Kind != SelectionKind.OwnUnits)
            {
                Clear();
            }

            foreach (EntityId id in ids)
            {
                if (!units.Contains(id))
                {
                    units.Add(id);
                }
            }

            Kind = units.Count > 0 ? SelectionKind.OwnUnits : SelectionKind.None;
        }

        /// <summary>Shift + klik na vlastní jednotku: přidá ji, nebo ji z výběru odebere.</summary>
        public void ToggleUnit(EntityId id)
        {
            if (Kind != SelectionKind.OwnUnits)
            {
                SetUnits(new[] { id });
                return;
            }

            if (!units.Remove(id))
            {
                units.Add(id);
            }

            Kind = units.Count > 0 ? SelectionKind.OwnUnits : SelectionKind.None;
        }

        /// <summary>Odebere jednotku z výběru (Shift + klik v mřížce panelu); nevybranou ignoruje.</summary>
        public void RemoveUnit(EntityId id)
        {
            if (units.Remove(id) && units.Count == 0)
            {
                Clear();
            }
        }

        /// <summary>Vybere jednu budovu (vlastní nebo cizí) nebo cizí jednotku.</summary>
        public void SetSingle(EntityId id, SelectionKind kind)
        {
            Clear();
            Single = id;
            Kind = kind;
        }

        /// <summary>
        /// Zapomene, co už neexistuje nebo co pohled přestal vidět (cizí jednotka
        /// zmizela v mlze, budova byla zničena). Volá se po kroku simulace.
        /// </summary>
        /// <param name="isAlive">Existuje objekt a smí ho pohled ukázat?</param>
        public void Prune(System.Func<EntityId, bool> isAlive)
        {
            units.RemoveAll(id => !isAlive(id));
            if (Single.IsValid && !isAlive(Single))
            {
                Single = default;
            }

            if (units.Count == 0 && !Single.IsValid)
            {
                Kind = SelectionKind.None;
            }
        }

        /// <summary>Vybrané vlastní jednotky, které ve světě ještě žijí (pro příkaz).</summary>
        public List<Entity> LiveUnits(World world)
        {
            var result = new List<Entity>(units.Count);
            foreach (EntityId id in units)
            {
                if (world.TryGetEntity(id, out Entity? entity))
                {
                    result.Add(entity);
                }
            }

            return result;
        }
    }
}
