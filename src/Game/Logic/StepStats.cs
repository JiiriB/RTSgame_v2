using System;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Klouzavá statistika délky kroku simulace pro ladicí panel (průměr a maximum
    /// z posledních <see cref="WindowSize"/> kroků).
    /// </summary>
    /// <remarks>
    /// Kruhový buffer (ring buffer): nové měření přepíše nejstarší, takže průměr
    /// i maximum odpovídají „posledním 10 sekundám“ a starší špička z nich vypadne.
    /// Měření (<c>Stopwatch</c>) je v prezentaci – do simulace se čas nikdy nedostane.
    /// </remarks>
    public sealed class StepStats
    {
        /// <summary>Počet kroků v okně = 10 s hry při 10 krocích za sekundu.</summary>
        public const int WindowSize = 100;

        private readonly double[] samples = new double[WindowSize];
        private int next;
        private int count;

        /// <summary>Počet měření v okně (nejvýš <see cref="WindowSize"/>).</summary>
        public int Count => count;

        /// <summary>Přidá délku jednoho kroku v milisekundách.</summary>
        public void Add(double milliseconds)
        {
            samples[next] = milliseconds;
            next = (next + 1) % WindowSize;
            count = Math.Min(count + 1, WindowSize);
        }

        /// <summary>Průměr v milisekundách (0 bez měření).</summary>
        public double Average
        {
            get
            {
                double sum = 0;
                for (int i = 0; i < count; i++)
                {
                    sum += samples[i];
                }

                return count == 0 ? 0 : sum / count;
            }
        }

        /// <summary>Maximum v milisekundách (0 bez měření).</summary>
        public double Max
        {
            get
            {
                double max = 0;
                for (int i = 0; i < count; i++)
                {
                    max = Math.Max(max, samples[i]);
                }

                return max;
            }
        }
    }
}
