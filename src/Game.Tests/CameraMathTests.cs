using System;
using Rts.Game.Logic;
using Xunit;

namespace Rts.Game.Tests
{
    /// <summary>
    /// Testy matematiky RTS kamery: sklon 55°, meze přiblížení, omezení na mapu,
    /// posun u okraje a průsečík paprsku myši se zemí.
    /// </summary>
    public class CameraMathTests
    {
        private const float Tolerance = 1e-3f;

        /// <summary>
        /// Při sklonu 55° je kamera ve výšce h o h / tan 55° (≈ 0,70 h) jižněji než
        /// bod pohledu. Ověřuje, že geometrie kamery odpovídá rozhodnutí „šikmý pohled 55°“.
        /// </summary>
        [Fact]
        public void BackOffset_At55Degrees()
        {
            float offset = CameraMath.BackOffset(30f, 55f);
            Assert.InRange(offset, 21.006f - Tolerance, 21.006f + Tolerance);

            // Úhel paprsku z kamery na bod pohledu je opravdu 55°.
            float angle = MathF.Atan2(30f, offset) * 180f / MathF.PI;
            Assert.InRange(angle, 55f - Tolerance, 55f + Tolerance);
        }

        /// <summary>Kamera nesmí opustit mapu: bod pohledu se ořízne na plochu mapy.</summary>
        [Fact]
        public void ClampFocus_KeepsFocusOnMap()
        {
            Assert.Equal((0f, 256f), CameraMath.ClampFocus(-10f, 300f, 256, 256));
            Assert.Equal((100f, 50f), CameraMath.ClampFocus(100f, 50f, 256, 256));
            Assert.Equal((512f, 0f), CameraMath.ClampFocus(1000f, -1f, 512, 512));
        }

        /// <summary>
        /// Zoom kolečkem je exponenciální a nikdy nepřekročí meze z nastavení
        /// (min. a max. výška kamery).
        /// </summary>
        [Fact]
        public void Zoom_StaysWithinLimits()
        {
            var settings = new CameraSettings();
            float closer = CameraMath.Zoom(30f, 1, settings);
            Assert.True(closer < 30f);
            Assert.InRange(CameraMath.Zoom(30f, -1, settings), 30f * settings.ZoomStepFactor - Tolerance, 30f * settings.ZoomStepFactor + Tolerance);
            Assert.Equal(settings.MinHeight, CameraMath.Zoom(30f, 100, settings));
            Assert.Equal(settings.MaxHeight, CameraMath.Zoom(30f, -100, settings));
        }

        /// <summary>Plynulý zoom se blíží cíli a nepřestřelí ho; za delší čas je blíž.</summary>
        [Fact]
        public void Smooth_ApproachesTargetWithoutOvershoot()
        {
            float a = CameraMath.Smooth(10f, 20f, 12f, 1f / 60f);
            float b = CameraMath.Smooth(10f, 20f, 12f, 1f / 10f);
            Assert.InRange(a, 10f, 20f);
            Assert.InRange(b, a, 20f);
        }

        /// <summary>Posun u okraje: myš v pásu u okraje posouvá daným směrem, uprostřed a mimo okno ne.</summary>
        [Fact]
        public void EdgeScroll_Directions()
        {
            Assert.Equal((-1, -1), CameraMath.EdgeScrollDirection(2, 3, 1920, 1080, 6));
            Assert.Equal((1, 1), CameraMath.EdgeScrollDirection(1919, 1079, 1920, 1080, 6));
            Assert.Equal((0, 0), CameraMath.EdgeScrollDirection(960, 540, 1920, 1080, 6));
            Assert.Equal((0, 0), CameraMath.EdgeScrollDirection(-5, 540, 1920, 1080, 6));
        }

        /// <summary>
        /// Paprsek z kamery dolů protne zem ve správném bodě; paprsek vodorovně
        /// nebo nahoru zem nepotká (tažení kamery myší by jinak skočilo do nekonečna).
        /// </summary>
        [Fact]
        public void IntersectGround_HitsPlaneOrReportsMiss()
        {
            Assert.True(CameraMath.IntersectGround(10f, 20f, 30f, 0f, -1f, -1f, out float x, out float z));
            Assert.Equal(10f, x);
            Assert.Equal(10f, z);
            Assert.False(CameraMath.IntersectGround(0f, 20f, 0f, 0f, 0.2f, -1f, out _, out _));
            Assert.False(CameraMath.IntersectGround(0f, 20f, 0f, 1f, 0f, 0f, out _, out _));
        }

        /// <summary>Oddálená kamera se posouvá rychleji (stejný pohyb na obrazovce).</summary>
        [Fact]
        public void PanSpeed_ScalesWithHeight()
        {
            var settings = new CameraSettings();
            Assert.Equal(settings.PanSpeed, CameraMath.PanSpeed(settings.ReferenceHeight, settings));
            Assert.Equal(settings.PanSpeed * 2f, CameraMath.PanSpeed(settings.ReferenceHeight * 2f, settings));
        }
    }
}
