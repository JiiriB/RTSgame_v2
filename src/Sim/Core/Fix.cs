using System;

namespace Rts.Sim.Core
{
    /// <summary>
    /// Číslo s pevnou desetinnou čárkou (fixed-point) – náhrada za <c>float</c>
    /// v simulaci. Uvnitř je jediné celé číslo <see cref="Raw"/> typu <c>long</c>,
    /// které vyjadřuje hodnotu vynásobenou škálou <see cref="Scale"/> (1024).
    /// Např. 1,5 je uloženo jako 1536, 1 dlaždice mapy je <see cref="One"/> = 1024.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Princip: místo „1,5“ si pamatujeme „1536 dílků po 1/1024“.
    /// Sčítání a odčítání je obyčejné celočíselné. Při násobení se škála
    /// započítá dvakrát (1024 · 1024), proto se výsledek jednou vydělí škálou;
    /// při dělení naopak dělenec škálou předem vynásobíme.
    /// </para>
    /// <para>
    /// DETERMINISMUS: celočíselná aritmetika dává na každém CPU, OS i verzi .NET
    /// bit po bitu stejný výsledek. U <c>float</c>/<c>double</c> to zaručeno není
    /// (různé instrukční sady, FMA, optimalizace JIT) – a v lockstep multiplayeru
    /// by i rozdíl v posledním bitu časem vedl k desyncu.
    /// </para>
    /// <para>
    /// Všechny aritmetické operace jsou <c>checked</c>: přetečení vyhodí
    /// <see cref="OverflowException"/> místo tichého „přetočení“ na nesmyslné číslo.
    /// Chyba se tak projeví hned v testu, ne jako záhadné chování o hodinu hry později.
    /// </para>
    /// </remarks>
    public readonly struct Fix : IEquatable<Fix>, IComparable<Fix>
    {
        /// <summary>
        /// Počet bitů desetinné části. Škála = 2^10 = 1024 (viz CLAUDE.md, sekce 1).
        /// </summary>
        public const int FractionBits = 10;

        /// <summary>
        /// Škála: kolik surových jednotek odpovídá hodnotě 1. Mocnina dvou,
        /// aby šlo převádět na celé dlaždice posunem bitů.
        /// </summary>
        public const long Scale = 1L << FractionBits;

        /// <summary>
        /// Největší surová hodnota, ze které umí <see cref="Sqrt"/> spočítat
        /// odmocninu. Vstup se před odmocněním násobí škálou (posun o 10 bitů)
        /// a musí se vejít do <c>ulong</c> (64 bitů) → vstup má nejvýš 54 bitů.
        /// To je přes 17 bilionů dlaždic – v praxi nedosažitelné.
        /// </summary>
        public const long MaxSqrtRaw = (1L << (64 - FractionBits)) - 1;

        /// <summary>Hodnota 0.</summary>
        public static readonly Fix Zero = new Fix(0);

        /// <summary>Hodnota 1 (= jedna dlaždice mapy).</summary>
        public static readonly Fix One = new Fix(Scale);

        /// <summary>Hodnota 0,5.</summary>
        public static readonly Fix Half = new Fix(Scale / 2);

        /// <summary>Nejmenší zobrazitelná kladná hodnota (1/1024).</summary>
        public static readonly Fix Epsilon = new Fix(1);

        /// <summary>Největší zobrazitelná hodnota (cca 9 · 10^15).</summary>
        public static readonly Fix MaxValue = new Fix(long.MaxValue);

        /// <summary>Nejmenší (nejzápornější) zobrazitelná hodnota.</summary>
        public static readonly Fix MinValue = new Fix(long.MinValue);

        /// <summary>
        /// Surová (vnitřní) hodnota = skutečná hodnota · 1024.
        /// Používá se pro hash stavu, serializaci a přesné výpočty
        /// (např. délka vektoru v <see cref="FixVec2"/>).
        /// </summary>
        public readonly long Raw;

        private Fix(long raw)
        {
            Raw = raw;
        }

        /// <summary>
        /// Vytvoří <see cref="Fix"/> přímo ze surové hodnoty (bez násobení škálou).
        /// <c>FromRaw(512)</c> je 0,5.
        /// </summary>
        public static Fix FromRaw(long raw) => new Fix(raw);

        /// <summary>
        /// Převede celé číslo na <see cref="Fix"/>: <c>FromInt(3)</c> je 3,0.
        /// </summary>
        /// <remarks>
        /// Vstup je <c>int</c>, takže výsledek se do <c>long</c> vejde vždy
        /// (2^31 · 2^10 = 2^41) a přetečení tu nehrozí.
        /// </remarks>
        public static Fix FromInt(int value) => new Fix((long)value << FractionBits);

        /// <summary>
        /// Vytvoří zlomek <paramref name="numerator"/> / <paramref name="denominator"/>,
        /// např. <c>FromFraction(3, 2)</c> = 1,5. Hodí se pro hodnoty z herních dat
        /// („rychlost 3/10 dlaždice za krok“) bez použití desetinných čísel.
        /// Výsledek se zaokrouhlí k nule.
        /// </summary>
        /// <exception cref="DivideByZeroException">Když je jmenovatel 0.</exception>
        public static Fix FromFraction(long numerator, long denominator)
        {
            // DETERMINISMUS: celočíselné dělení v C# zaokrouhluje vždy k nule
            // (−7 / 2 = −3), na všech platformách stejně.
            return new Fix(checked(numerator * Scale) / denominator);
        }

        /// <summary>
        /// Celá část zaokrouhlená DOLŮ (k −∞): 1,7 → 1; −0,5 → −1.
        /// Správná volba pro převod pozice na index dlaždice – dlaždice −1
        /// pokrývá interval ⟨−1; 0), takže −0,5 do ní patří.
        /// </summary>
        public int FloorToInt()
        {
            // Aritmetický posun doprava u záporných čísel zaokrouhluje k −∞,
            // což je přesně definice „floor“.
            return checked((int)(Raw >> FractionBits));
        }

        /// <summary>
        /// Celá část zaokrouhlená K NULE (useknutí desetinné části): 1,7 → 1; −1,7 → −1.
        /// Odpovídá chování přetypování <c>(int)</c> u desetinných čísel.
        /// </summary>
        public int ToIntTruncated()
        {
            return checked((int)(Raw / Scale));
        }

        /// <summary>
        /// Zaokrouhlí na nejbližší celé číslo; přesná polovina se zaokrouhlí
        /// směrem nahoru (k +∞): 1,5 → 2; −1,5 → −1; −1,6 → −2.
        /// </summary>
        public int RoundToInt()
        {
            // Přičtení 0,5 a floor = klasické zaokrouhlení „polovina nahoru“.
            return checked((int)((Raw + Scale / 2) >> FractionBits));
        }

        /// <summary>Absolutní hodnota. Pro <see cref="MinValue"/> vyhodí přetečení.</summary>
        public static Fix Abs(Fix value) => value.Raw < 0 ? -value : value;

        /// <summary>Menší ze dvou hodnot.</summary>
        public static Fix Min(Fix a, Fix b) => a.Raw <= b.Raw ? a : b;

        /// <summary>Větší ze dvou hodnot.</summary>
        public static Fix Max(Fix a, Fix b) => a.Raw >= b.Raw ? a : b;

        /// <summary>
        /// Omezí hodnotu do intervalu ⟨<paramref name="min"/>; <paramref name="max"/>⟩.
        /// </summary>
        public static Fix Clamp(Fix value, Fix min, Fix max)
        {
            if (min.Raw > max.Raw)
            {
                throw new ArgumentException("Clamp: min je větší než max.");
            }

            return Max(min, Min(max, value));
        }

        /// <summary>
        /// Druhá odmocnina čísla <paramref name="value"/>, zaokrouhlená dolů
        /// na nejbližší surovou jednotku (1/1024).
        /// </summary>
        /// <remarks>
        /// Princip: hledáme r takové, že (r/1024)² = x/1024, tedy r² = x · 1024.
        /// Stačí tedy vynásobit surovou hodnotu škálou a vzít celočíselnou
        /// odmocninu (<see cref="IntegerSqrt"/>). Žádný <c>double</c> se nepoužije.
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException">Pro záporný vstup.</exception>
        /// <exception cref="OverflowException">Pro vstup větší než <see cref="MaxSqrtRaw"/>.</exception>
        public static Fix Sqrt(Fix value)
        {
            if (value.Raw < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Odmocnina ze záporného čísla.");
            }

            if (value.Raw > MaxSqrtRaw)
            {
                throw new OverflowException("Fix.Sqrt: vstup je příliš velký.");
            }

            ulong scaled = (ulong)value.Raw << FractionBits;
            return new Fix((long)IntegerSqrt(scaled));
        }

        /// <summary>
        /// Celočíselná odmocnina: největší celé r, pro které platí r² ≤ <paramref name="value"/>.
        /// Např. IntegerSqrt(10) = 3. Výsledek se vždy vejde do 32 bitů.
        /// </summary>
        /// <remarks>
        /// Algoritmus „bit po bitu“ (digit-by-digit, binární obdoba písemného
        /// odmocňování ze školy). Výsledek skládáme od nejvyššího bitu: v každém
        /// kroku zkusíme přidat další bit a ponecháme ho, pokud se druhá mocnina
        /// pořád vejde pod vstup. Proměnná <c>bit</c> je vždy sudá mocnina dvou
        /// (4^k), protože odmocnina z 4^k je 2^k – posouvá se o 2 bity za krok.
        ///
        /// Výhody oproti Newtonově metodě: pevný počet kroků (nejvýš 32), žádné
        /// dělení, žádný odhad počáteční hodnoty a triviálně ověřitelná správnost.
        /// DETERMINISMUS: pouze sčítání, odčítání, posuny a porovnání celých čísel.
        /// </remarks>
        public static ulong IntegerSqrt(ulong value)
        {
            ulong remainder = value;
            ulong result = 0;

            // Nejvyšší mocnina 4, která se vejde do ulong (2^62).
            ulong bit = 1UL << 62;

            // Přeskočíme mocniny 4 větší než vstup – nemohou být součástí výsledku.
            while (bit > remainder)
            {
                bit >>= 2;
            }

            while (bit != 0)
            {
                // Zkoušíme k dosavadnímu výsledku r přidat bit b = √bit.
                // Druhá mocnina by vzrostla o (r + b)² − r² = 2·r·b + b².
                // Proměnná `result` drží právě 2·r·b (proto se každým krokem
                // posouvá o 1 doprava, když se b zmenší na polovinu) a `bit` je b².
                // Podmínka tedy zní: „vejde se přírůstek do zbytku?“
                if (remainder >= result + bit)
                {
                    remainder -= result + bit;
                    result = (result >> 1) + bit;
                }
                else
                {
                    result >>= 1;
                }

                bit >>= 2;
            }

            return result;
        }

        /// <summary>Součet. Při přetečení vyhodí <see cref="OverflowException"/>.</summary>
        public static Fix operator +(Fix a, Fix b) => new Fix(checked(a.Raw + b.Raw));

        /// <summary>Rozdíl. Při přetečení vyhodí <see cref="OverflowException"/>.</summary>
        public static Fix operator -(Fix a, Fix b) => new Fix(checked(a.Raw - b.Raw));

        /// <summary>Opačná hodnota. Pro <see cref="MinValue"/> vyhodí přetečení.</summary>
        public static Fix operator -(Fix a) => new Fix(checked(-a.Raw));

        /// <summary>
        /// Součin dvou čísel, zaokrouhlený k nule na surovou jednotku.
        /// Při přetečení vyhodí <see cref="OverflowException"/>.
        /// </summary>
        /// <remarks>
        /// Mezivýsledek a.Raw · b.Raw má škálu 1024² a musí se vejít do <c>long</c>.
        /// Pro souřadnice mapy 256×256 (surově nejvýš 2^18) je součin nejvýš 2^36,
        /// rezerva je tedy obrovská (limit je 2^63).
        /// </remarks>
        public static Fix operator *(Fix a, Fix b)
        {
            // DETERMINISMUS + SYMETRIE: dělíme (k nule), ne posouváme (k −∞).
            // Díky tomu platí (−a)·b == −(a·b), takže zrcadlově otočené situace
            // (např. jednotka jdoucí vlevo vs. vpravo) dávají zrcadlové výsledky.
            return new Fix(checked(a.Raw * b.Raw) / Scale);
        }

        /// <summary>Součin s celým číslem (bez ztráty přesnosti).</summary>
        public static Fix operator *(Fix a, int b) => new Fix(checked(a.Raw * b));

        /// <summary>Součin s celým číslem (bez ztráty přesnosti).</summary>
        public static Fix operator *(int a, Fix b) => new Fix(checked(a * b.Raw));

        /// <summary>
        /// Podíl dvou čísel, zaokrouhlený k nule na surovou jednotku.
        /// </summary>
        /// <exception cref="DivideByZeroException">Při dělení nulou.</exception>
        /// <exception cref="OverflowException">Když se dělenec vynásobený škálou nevejde do <c>long</c>.</exception>
        public static Fix operator /(Fix a, Fix b)
        {
            // Dělenec předem vynásobíme škálou, jinak by se škály vyrušily
            // a přišli bychom o desetinnou část (1024·3 / 1024·2 = 1, ne 1,5).
            // Násobíme (checked), ne posouváme – posun přetečení neodhalí.
            return new Fix(checked(a.Raw * Scale) / b.Raw);
        }

        /// <summary>Podíl celým číslem, zaokrouhlený k nule.</summary>
        /// <exception cref="DivideByZeroException">Při dělení nulou.</exception>
        public static Fix operator /(Fix a, int b) => new Fix(a.Raw / b);

        /// <summary>Porovnání rovnosti.</summary>
        public static bool operator ==(Fix a, Fix b) => a.Raw == b.Raw;

        /// <summary>Porovnání nerovnosti.</summary>
        public static bool operator !=(Fix a, Fix b) => a.Raw != b.Raw;

        /// <summary>Menší než.</summary>
        public static bool operator <(Fix a, Fix b) => a.Raw < b.Raw;

        /// <summary>Větší než.</summary>
        public static bool operator >(Fix a, Fix b) => a.Raw > b.Raw;

        /// <summary>Menší nebo rovno.</summary>
        public static bool operator <=(Fix a, Fix b) => a.Raw <= b.Raw;

        /// <summary>Větší nebo rovno.</summary>
        public static bool operator >=(Fix a, Fix b) => a.Raw >= b.Raw;

        /// <summary>Vrací true, pokud mají obě hodnoty stejnou surovou hodnotu.</summary>
        public bool Equals(Fix other) => Raw == other.Raw;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is Fix other && Equals(other);

        /// <summary>
        /// Hash kód pro použití ve slovnících.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: <c>long.GetHashCode</c> je čistě aritmetický (není
        /// náhodně solený jako u <c>string</c>), takže je stejný na všech počítačích.
        /// Pro hash stavu hry se ale používá přímo <see cref="Raw"/>.
        /// </remarks>
        public override int GetHashCode() => Raw.GetHashCode();

        /// <summary>
        /// Porovná s jinou hodnotou: záporné číslo = menší, 0 = rovno, kladné = větší.
        /// Umožňuje stabilní řazení (např. podle vzdálenosti).
        /// </summary>
        public int CompareTo(Fix other) => Raw.CompareTo(other.Raw);

        /// <summary>
        /// Textová podoba se třemi desetinnými místy (useknutými), např. „-1.500“.
        /// Jen pro ladění a logy – počítá se bez <c>double</c>, takže je i výpis
        /// na všech počítačích stejný (hodí se pro porovnání logů při hledání desyncu).
        /// </summary>
        public override string ToString()
        {
            // Pracujeme s absolutní hodnotou v ulong, aby fungoval i MinValue
            // (jeho opačná hodnota se do long nevejde).
            bool negative = Raw < 0;
            ulong magnitude = negative ? (ulong)(-(Raw + 1)) + 1 : (ulong)Raw;

            ulong integerPart = magnitude >> FractionBits;
            ulong fractionRaw = magnitude & (ulong)(Scale - 1);

            // Desetinná část v tisícinách: fractionRaw/1024 · 1000, useknuto.
            const ulong Thousandths = 1000;
            ulong fractionThousandths = fractionRaw * Thousandths / (ulong)Scale;

            string sign = negative ? "-" : string.Empty;
            return sign + integerPart.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "." + fractionThousandths.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
