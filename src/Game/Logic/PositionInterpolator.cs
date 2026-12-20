using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Pamatuje si pozice jednotek ze dvou posledních kroků simulace a mezi nimi
    /// interpoluje – jen vizuálně, simulace o tom neví (CLAUDE.md, „Herní takt“).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Simulace běží 10 kroků za sekundu, monitor ukazuje 60+ snímků. Kdyby se
    /// jednotka kreslila na pozici z posledního kroku, skákala by 10× za sekundu.
    /// Interpolace kreslí jednotku mezi předposlední (<c>Prev</c>) a poslední
    /// (<c>Current</c>) pozicí podle <see cref="TickClock.Alpha"/>.
    /// Cena: obraz je o jeden krok (100 ms) pozadu za simulací. To je obvyklé
    /// a hráč to nepozná; alternativa EXTRAPOLACE (odhad budoucí pozice) by
    /// zpoždění neměla, ale při změně směru by jednotka „přestřelila“ a cukla zpět.
    /// </para>
    /// <para>
    /// Pozice se převádí z <see cref="Fix"/> na <c>float</c> – v prezentaci je
    /// float v pořádku, simulace ho nikdy nedostane zpět.
    /// </para>
    /// <para>
    /// Slovník podle <see cref="EntityId"/> se tu smí procházet v libovolném
    /// pořadí: výsledek nikam do simulace nejde (pravidlo pevného pořadí platí
    /// jen pro <c>src/Sim</c>).
    /// </para>
    /// </remarks>
    public sealed class PositionInterpolator
    {
        /// <summary>
        /// Posun za jeden krok delší než tolik dlaždic se neinterpoluje, jednotka se
        /// přesune hned (teleport – např. budoucí kouzlo). Normální rychlost je pod
        /// 1 dlaždicí za krok, takže běžný pohyb tímto limitem nikdy neprojde.
        /// </summary>
        public const float TeleportDistanceTiles = 4f;

        /// <summary>Uložené pozice jedné jednotky.</summary>
        private struct Sample
        {
            public float PrevX;
            public float PrevY;
            public float CurrentX;
            public float CurrentY;

            /// <summary>Číslo zachycení, ve kterém byla jednotka naposledy vidět.</summary>
            public int Stamp;
        }

        private readonly Dictionary<int, Sample> samples = new Dictionary<int, Sample>();

        /// <summary>Opakovaně používaný seznam pro mazání zaniklých jednotek (bez alokací každý krok).</summary>
        private readonly List<int> stale = new List<int>();

        /// <summary>Pořadové číslo posledního <see cref="Capture"/>.</summary>
        private int stamp;

        /// <summary>Počet sledovaných jednotek (po posledním <see cref="Capture"/>).</summary>
        public int Count => samples.Count;

        /// <summary>Převod fixed-pointu na float pro zobrazení (1 dlaždice = 1,0).</summary>
        public static float ToFloat(Fix value) => value.Raw / (float)Fix.Scale;

        /// <summary>
        /// Zachytí pozice po kroku simulace: dosavadní „poslední“ pozice se stane
        /// „předposlední“. Nová jednotka dostane obě pozice stejné (neletí odnikud),
        /// zaniklá jednotka se zapomene.
        /// </summary>
        /// <param name="entities">Všechny jednotky světa (<see cref="World.Entities"/>).</param>
        public void Capture(IReadOnlyList<Entity> entities)
        {
            stamp++;
            foreach (Entity entity in entities)
            {
                float x = ToFloat(entity.Position.X);
                float y = ToFloat(entity.Position.Y);
                int id = entity.Id.Value;
                Sample sample;
                if (samples.TryGetValue(id, out Sample previous) && previous.Stamp == stamp - 1)
                {
                    sample.PrevX = previous.CurrentX;
                    sample.PrevY = previous.CurrentY;
                    float dx = x - previous.CurrentX;
                    float dy = y - previous.CurrentY;
                    if ((dx * dx) + (dy * dy) > TeleportDistanceTiles * TeleportDistanceTiles)
                    {
                        sample.PrevX = x;
                        sample.PrevY = y;
                    }
                }
                else
                {
                    sample.PrevX = x;
                    sample.PrevY = y;
                }

                sample.CurrentX = x;
                sample.CurrentY = y;
                sample.Stamp = stamp;
                samples[id] = sample;
            }

            stale.Clear();
            foreach (KeyValuePair<int, Sample> pair in samples)
            {
                if (pair.Value.Stamp != stamp)
                {
                    stale.Add(pair.Key);
                }
            }

            foreach (int id in stale)
            {
                samples.Remove(id);
            }
        }

        /// <summary>
        /// Vizuální pozice jednotky mezi posledními dvěma kroky.
        /// </summary>
        /// <param name="id">Jednotka.</param>
        /// <param name="alpha">0 = předposlední krok, 1 = poslední krok (<see cref="TickClock.Alpha"/>).</param>
        /// <param name="x">Pozice X v dlaždicích.</param>
        /// <param name="y">Pozice Y v dlaždicích (v Godotu osa Z).</param>
        /// <returns>False, když jednotku ještě žádný <see cref="Capture"/> neviděl.</returns>
        public bool TryGet(EntityId id, float alpha, out float x, out float y)
        {
            if (!samples.TryGetValue(id.Value, out Sample sample))
            {
                x = 0;
                y = 0;
                return false;
            }

            x = sample.PrevX + ((sample.CurrentX - sample.PrevX) * alpha);
            y = sample.PrevY + ((sample.CurrentY - sample.PrevY) * alpha);
            return true;
        }
    }
}
