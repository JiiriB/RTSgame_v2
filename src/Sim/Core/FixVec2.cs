using System;

namespace Rts.Sim.Core
{
    /// <summary>
    /// Dvourozměrný vektor ze dvou <see cref="Fix"/> čísel – pozice, směr
    /// nebo rychlost na mapě. Jednotka = 1 dlaždice.
    /// </summary>
    /// <remarks>
    /// Neměnný (<c>readonly struct</c>): každá operace vrací nový vektor.
    /// Struktura se kopíruje hodnotou, takže nehrozí, že by si dvě entity
    /// omylem sdílely a navzájem přepisovaly jednu pozici.
    /// </remarks>
    public readonly struct FixVec2 : IEquatable<FixVec2>
    {
        /// <summary>
        /// Největší absolutní surová hodnota složky, pro kterou je zaručeno,
        /// že <see cref="Length"/> a <see cref="LengthSquared"/> nepřetečou.
        /// </summary>
        /// <remarks>
        /// Délka se počítá z X.Raw² + Y.Raw², což se musí vejít do <c>long</c> (&lt; 2^63).
        /// Pro |složku| ≤ 2^31 − 1 platí 2 · (2^31 − 1)² = 2^63 − 2^33 + 2 &lt; 2^63. ✔
        /// To je ~2 miliony dlaždic; mapa 256×256 má surově nejvýš 2^18 – rezerva je obrovská.
        /// </remarks>
        public const long MaxSafeComponentRaw = int.MaxValue;

        /// <summary>Nulový vektor (0, 0).</summary>
        public static readonly FixVec2 Zero = new FixVec2(Fix.Zero, Fix.Zero);

        /// <summary>Jednotkový vektor ve směru +X (1, 0).</summary>
        public static readonly FixVec2 UnitX = new FixVec2(Fix.One, Fix.Zero);

        /// <summary>Jednotkový vektor ve směru +Y (0, 1).</summary>
        public static readonly FixVec2 UnitY = new FixVec2(Fix.Zero, Fix.One);

        /// <summary>Složka X.</summary>
        public readonly Fix X;

        /// <summary>Složka Y.</summary>
        public readonly Fix Y;

        /// <summary>Vytvoří vektor ze dvou složek.</summary>
        public FixVec2(Fix x, Fix y)
        {
            X = x;
            Y = y;
        }

        /// <summary>Vytvoří vektor z celých čísel (v dlaždicích): <c>FromInt(3, 4)</c> = (3,0; 4,0).</summary>
        public static FixVec2 FromInt(int x, int y) => new FixVec2(Fix.FromInt(x), Fix.FromInt(y));

        /// <summary>
        /// Jednotkový vektor ve směru úhlu <paramref name="angle"/> (úhlové jednotky
        /// <see cref="FixMath"/>, celá otočka = 1024): (cos, sin).
        /// </summary>
        public static FixVec2 FromAngle(int angle) => new FixVec2(FixMath.Cos(angle), FixMath.Sin(angle));

        /// <summary>
        /// Druhá mocnina délky (X² + Y²) jako <see cref="Fix"/>.
        /// </summary>
        /// <remarks>
        /// Typické použití: „je cíl v dosahu?“ → <c>DistanceSquared(a, b) &lt;= range * range</c>.
        /// Ušetří se odmocnina a porovnání je přesné. Výsledek je zaokrouhlen
        /// k nule na 1/1024, takže pro velmi krátké vektory (pod ~1/32 dlaždice)
        /// vyjde 0 – na porovnávání dosahu to nevadí; pro přesnou délku použij <see cref="Length"/>.
        /// </remarks>
        public Fix LengthSquared()
        {
            return Fix.FromRaw(RawLengthSquared() / Fix.Scale);
        }

        /// <summary>
        /// Délka vektoru √(X² + Y²), zaokrouhlená dolů na 1/1024.
        /// </summary>
        /// <remarks>
        /// Trik pro přesnost: odmocninu počítáme přímo ze surových hodnot.
        /// Pro surové složky xr = X·1024, yr = Y·1024 platí
        /// √(xr² + yr²) = 1024 · √(X² + Y²) – tedy přímo surová hodnota délky.
        /// Kdybychom šli přes <see cref="LengthSquared"/> (už zaokrouhlené
        /// na 1/1024) a pak <see cref="Fix.Sqrt"/>, ztratili bychom u krátkých
        /// vektorů skoro všechnu přesnost: vektor (1/1024, 1/1024) by měl délku 0.
        /// </remarks>
        /// <exception cref="OverflowException">Když složka přesáhne <see cref="MaxSafeComponentRaw"/>.</exception>
        public Fix Length()
        {
            return Fix.FromRaw((long)Fix.IntegerSqrt((ulong)RawLengthSquared()));
        }

        /// <summary>
        /// Vrátí vektor stejného směru s délkou 1 (s přesností na pár jednotek 1/1024).
        /// Nulový vektor nemá směr – pro něj se vrací <see cref="Zero"/>.
        /// </summary>
        /// <remarks>
        /// Vracet nulu místo výjimky je záměr: v simulaci běžně nastane situace
        /// „jednotka už stojí v cíli“ a směr k cíli je pak nulový. Volající
        /// nemusí tento případ ošetřovat zvlášť – jednotka se prostě nepohne.
        /// </remarks>
        public FixVec2 Normalized()
        {
            long xr = X.Raw;
            long yr = Y.Raw;
            if (xr == 0 && yr == 0)
            {
                return Zero;
            }

            // Zvýšení přesnosti u krátkých vektorů: délka se zaokrouhluje na celé
            // surové jednotky, takže u vektoru (1, 1) by vyšla 1 místo 1,414 a výsledek
            // by měl délku 1,41. Směr se ale vynásobením nezmění – krátký vektor
            // proto dočasně zvětšíme 1024× a relativní chyba délky klesne pod 0,1 %.
            // Dlouhé vektory (≥ NormalizePrecisionLimit) jsou přesné i bez toho.
            if (Math.Abs(xr) < NormalizePrecisionLimit && Math.Abs(yr) < NormalizePrecisionLimit)
            {
                xr *= Fix.Scale;
                yr *= Fix.Scale;
            }

            long length = (long)Fix.IntegerSqrt((ulong)checked(xr * xr + yr * yr));

            // Složka / délka, ve škále Fix: (xr · 1024) / délka.
            // Zaokrouhlení k nule je symetrické, takže (−v).Normalized() == −(v.Normalized()).
            long x = checked(xr * Fix.Scale) / length;
            long y = checked(yr * Fix.Scale) / length;
            return new FixVec2(Fix.FromRaw(x), Fix.FromRaw(y));
        }

        /// <summary>
        /// Hranice (surově 2^20 = 1024 dlaždic), pod kterou <see cref="Normalized"/>
        /// vektor před výpočtem zvětší 1024×. Po zvětšení má složka nejvýš 2^30,
        /// takže X² + Y² ≤ 2^61 a nic nepřeteče.
        /// </summary>
        private const long NormalizePrecisionLimit = 1L << 20;

        /// <summary>Vzdálenost dvou bodů (délka jejich rozdílu).</summary>
        public static Fix Distance(FixVec2 a, FixVec2 b) => (a - b).Length();

        /// <summary>
        /// Druhá mocnina vzdálenosti dvou bodů – bez odmocniny, vhodné pro
        /// porovnávání („kdo je nejblíž“, „je v dosahu“).
        /// </summary>
        public static Fix DistanceSquared(FixVec2 a, FixVec2 b) => (a - b).LengthSquared();

        /// <summary>
        /// Skalární součin a.X·b.X + a.Y·b.Y. Kladný = vektory míří „podobným“
        /// směrem, nula = jsou kolmé, záporný = míří proti sobě.
        /// </summary>
        public static Fix Dot(FixVec2 a, FixVec2 b) => a.X * b.X + a.Y * b.Y;

        /// <summary>
        /// 2D vektorový součin (z-složka 3D součinu) a.X·b.Y − a.Y·b.X.
        /// Kladný = b leží proti směru hodinových ručiček od a, záporný = po směru.
        /// Hodí se na test „na které straně přímky leží bod“.
        /// </summary>
        public static Fix Cross(FixVec2 a, FixVec2 b) => a.X * b.Y - a.Y * b.X;

        /// <summary>Součet vektorů.</summary>
        public static FixVec2 operator +(FixVec2 a, FixVec2 b) => new FixVec2(a.X + b.X, a.Y + b.Y);

        /// <summary>Rozdíl vektorů.</summary>
        public static FixVec2 operator -(FixVec2 a, FixVec2 b) => new FixVec2(a.X - b.X, a.Y - b.Y);

        /// <summary>Opačný vektor.</summary>
        public static FixVec2 operator -(FixVec2 a) => new FixVec2(-a.X, -a.Y);

        /// <summary>Násobení vektoru číslem.</summary>
        public static FixVec2 operator *(FixVec2 v, Fix s) => new FixVec2(v.X * s, v.Y * s);

        /// <summary>Násobení vektoru číslem.</summary>
        public static FixVec2 operator *(Fix s, FixVec2 v) => new FixVec2(v.X * s, v.Y * s);

        /// <summary>Násobení vektoru celým číslem (bez ztráty přesnosti).</summary>
        public static FixVec2 operator *(FixVec2 v, int s) => new FixVec2(v.X * s, v.Y * s);

        /// <summary>Dělení vektoru číslem.</summary>
        /// <exception cref="DivideByZeroException">Při dělení nulou.</exception>
        public static FixVec2 operator /(FixVec2 v, Fix s) => new FixVec2(v.X / s, v.Y / s);

        /// <summary>Porovnání rovnosti po složkách.</summary>
        public static bool operator ==(FixVec2 a, FixVec2 b) => a.X == b.X && a.Y == b.Y;

        /// <summary>Porovnání nerovnosti po složkách.</summary>
        public static bool operator !=(FixVec2 a, FixVec2 b) => !(a == b);

        /// <summary>Vrací true, pokud jsou obě složky stejné.</summary>
        public bool Equals(FixVec2 other) => this == other;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is FixVec2 other && Equals(other);

        /// <summary>
        /// Hash kód pro slovníky. DETERMINISMUS: počítá se ručně z <see cref="Fix.Raw"/>,
        /// ne přes <c>HashCode.Combine</c>, který je v .NET záměrně náhodně solený
        /// a v každém spuštění programu dává jiné číslo.
        /// </summary>
        public override int GetHashCode()
        {
            // Klasická kombinace „h = h·31 + další“ (stejný princip jako Java hashCode).
            const int HashMultiplier = 31;
            return unchecked(X.GetHashCode() * HashMultiplier + Y.GetHashCode());
        }

        /// <summary>Textová podoba pro ladění, např. „(1.500, -2.000)“.</summary>
        public override string ToString() => "(" + X + ", " + Y + ")";

        /// <summary>
        /// X.Raw² + Y.Raw² – druhá mocnina délky ve škále 1024² (bez zaokrouhlení).
        /// </summary>
        private long RawLengthSquared()
        {
            return checked(X.Raw * X.Raw + Y.Raw * Y.Raw);
        }
    }
}
