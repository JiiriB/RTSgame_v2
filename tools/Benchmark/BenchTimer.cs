using System;
using System.Diagnostics;

namespace Rts.Tools.Benchmark
{
    /// <summary>
    /// Jednoduché měření času: operaci spustí několikrát a vrátí MEDIÁN v ms.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Proč medián a ne průměr: jednotlivá měření občas „uletí“ (úklid paměti
    /// – garbage collection, jiný proces na CPU). Průměr by takový výkyv
    /// zkreslil, medián ho ignoruje.
    /// </para>
    /// <para>
    /// <b>Zahřátí (warm-up):</b> .NET překládá metody postupně („vrstvená
    /// kompilace“, tiered JIT): nejdřív rychle a bez optimalizací, po ~30 voláních
    /// na pozadí znovu s plnými optimalizacemi a podle profilu z běhu (dynamic PGO).
    /// Kdyby se měřilo hned, změřil by se neoptimalizovaný kód. Vrstvenou
    /// kompilaci záměrně NEvypínáme – hra v Godotu s ní běží také (a s PGO
    /// je flow field měřitelně rychlejší). Proto se operace před měřením
    /// opakuje aspoň <see cref="WarmUpMilliseconds"/> ms.
    /// </para>
    /// </remarks>
    internal static class BenchTimer
    {
        /// <summary>Počet milisekund v sekundě (převod tiků Stopwatch na ms).</summary>
        private const double MillisecondsPerSecond = 1000.0;

        /// <summary>Jak dlouho se operace před měřením „zahřívá“.</summary>
        private const double WarmUpMilliseconds = 1500.0;

        /// <summary>Nejmenší počet zahřívacích spuštění (i u pomalých operací).</summary>
        private const int MinWarmUpRuns = 3;

        /// <summary>
        /// Změří operaci <paramref name="action"/> <paramref name="repetitions"/>×
        /// (po zahřátí) a vrátí medián v milisekundách.
        /// </summary>
        public static double MedianMs(Action action, int repetitions)
        {
            long warmUpStart = Stopwatch.GetTimestamp();
            for (int run = 0; run < MinWarmUpRuns || ToMs(Stopwatch.GetTimestamp() - warmUpStart) < WarmUpMilliseconds; run++)
            {
                action();
            }

            var samples = new double[repetitions];
            for (int i = 0; i < repetitions; i++)
            {
                long start = Stopwatch.GetTimestamp();
                action();
                samples[i] = ToMs(Stopwatch.GetTimestamp() - start);
            }

            Array.Sort(samples);
            return samples[repetitions / 2];
        }

        /// <summary>Převede tiky <see cref="Stopwatch"/> na milisekundy.</summary>
        private static double ToMs(long ticks) => ticks * MillisecondsPerSecond / Stopwatch.Frequency;
    }
}
