using System;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Výpočty RTS kamery bez Godotu (testovatelné): kam se kamera dívá, jak daleko
    /// je za bodem pohledu, omezení na mapu, zoom, posun u okraje a průsečík
    /// paprsku myši se zemí.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Souřadnice: 1 dlaždice = 1 jednotka Godotu. Simulační X = Godot X,
    /// simulační Y (řádky mapy shora dolů) = Godot Z. Kamera se dívá „od jihu“
    /// – směrem k −Z (sever, horní okraj mapy), takže spodní řada mapy je hráči
    /// nejblíž. Stejnou konvenci používá výstup jednotek z budov (úkol 4.4).
    /// </para>
    /// <para>
    /// Kameru řídí BOD POHLEDU (focus) – místo na zemi uprostřed obrazovky – a výška.
    /// Poloha kamery se z nich odvodí: při sklonu α je kamera ve výšce h
    /// a o h / tan(α) jižněji než bod pohledu. Omezuje se bod pohledu (ne kamera),
    /// takže okraj mapy jde vždy dostat doprostřed obrazovky.
    /// </para>
    /// </remarks>
    public static class CameraMath
    {
        /// <summary>
        /// Omezí bod pohledu na plochu mapy (kamera nesmí opustit mapu).
        /// </summary>
        /// <param name="x">X bodu pohledu v dlaždicích.</param>
        /// <param name="z">Z (= simulační Y) bodu pohledu v dlaždicích.</param>
        /// <param name="mapWidth">Šířka mapy v dlaždicích.</param>
        /// <param name="mapHeight">Výška mapy v dlaždicích.</param>
        public static (float X, float Z) ClampFocus(float x, float z, int mapWidth, int mapHeight)
            => (Math.Clamp(x, 0f, mapWidth), Math.Clamp(z, 0f, mapHeight));

        /// <summary>
        /// O kolik dlaždic je kamera jižněji (+Z) než bod pohledu: h / tan(sklon).
        /// </summary>
        /// <param name="height">Výška kamery.</param>
        /// <param name="pitchDegrees">Sklon od vodorovné roviny (55°).</param>
        public static float BackOffset(float height, float pitchDegrees)
            => height / MathF.Tan(pitchDegrees * MathF.PI / 180f);

        /// <summary>
        /// Skutečná výška kamery nad úrovní 0: zvolená výška + kopec v bodě pohledu,
        /// nejméně však <paramref name="clearance"/> nad terénem přímo pod kamerou
        /// (kamera nesmí zajet do kopce ani do skály).
        /// </summary>
        public static float CameraY(float height, float hillAtFocus, float terrainUnderCamera, float clearance)
            => MathF.Max(height + hillAtFocus, terrainUnderCamera + clearance);

        /// <summary>
        /// Nová cílová výška po otočení kolečkem: kladné kroky = přiblížit.
        /// Zoom je exponenciální (každý krok ×/÷ <see cref="CameraSettings.ZoomStepFactor"/>),
        /// takže působí stejně citlivě blízko i daleko. Výsledek je v mezích nastavení.
        /// </summary>
        public static float Zoom(float height, int wheelSteps, CameraSettings settings)
        {
            float result = height * MathF.Pow(settings.ZoomStepFactor, -wheelSteps);
            return Math.Clamp(result, settings.MinHeight, settings.MaxHeight);
        }

        /// <summary>
        /// Plynulé přiblížení aktuální výšky k cílové (exponenciální útlum nezávislý na FPS).
        /// </summary>
        /// <param name="current">Aktuální výška.</param>
        /// <param name="target">Cílová výška.</param>
        /// <param name="sharpness">Rychlost (<see cref="CameraSettings.ZoomSmoothing"/>).</param>
        /// <param name="deltaSeconds">Čas snímku.</param>
        public static float Smooth(float current, float target, float sharpness, float deltaSeconds)
        {
            // 1 − e^(−k·dt): při 30 i 144 FPS dojde kamera k cíli za stejný čas.
            float t = 1f - MathF.Exp(-sharpness * deltaSeconds);
            return current + ((target - current) * t);
        }

        /// <summary>Rychlost posunu v dlaždicích za sekundu – úměrná výšce (oddálená kamera jede rychleji).</summary>
        public static float PanSpeed(float height, CameraSettings settings)
            => settings.PanSpeed * height / settings.ReferenceHeight;

        /// <summary>
        /// Směr posunu podle polohy myši u okraje obrazovky: −1 / 0 / +1 v X a Z
        /// (Z = −1 nahoru = na sever).
        /// </summary>
        /// <param name="mouseX">X myši v pixelech okna.</param>
        /// <param name="mouseY">Y myši v pixelech okna.</param>
        /// <param name="viewportWidth">Šířka okna.</param>
        /// <param name="viewportHeight">Výška okna.</param>
        /// <param name="margin">Šířka pásu u okraje v pixelech.</param>
        public static (int X, int Z) EdgeScrollDirection(float mouseX, float mouseY, float viewportWidth, float viewportHeight, int margin)
        {
            // Myš mimo okno (jiná aplikace, druhý monitor) kamerou nehýbe.
            if (mouseX < 0 || mouseY < 0 || mouseX > viewportWidth || mouseY > viewportHeight)
            {
                return (0, 0);
            }

            int x = mouseX < margin ? -1 : mouseX >= viewportWidth - margin ? 1 : 0;
            int z = mouseY < margin ? -1 : mouseY >= viewportHeight - margin ? 1 : 0;
            return (x, z);
        }

        /// <summary>
        /// Průsečík paprsku (z kamery přes myš) s vodorovnou rovinou <paramref name="planeY"/>.
        /// Pro klik na terén slouží <see cref="TerrainHeights.TryRaycast"/>; rovina zůstala
        /// pro tažení kamery, kde by zvlněný terén způsobil trhání.
        /// </summary>
        /// <returns>False, když paprsek míří vodorovně nebo nahoru a zemi nikdy nepotká.</returns>
        public static bool IntersectGround(
            float originX,
            float originY,
            float originZ,
            float directionX,
            float directionY,
            float directionZ,
            out float x,
            out float z,
            float planeY = 0f)
        {
            x = 0;
            z = 0;
            if (directionY >= -1e-6f)
            {
                return false;
            }

            // Bod paprsku: origin + t·direction; na rovině platí originY + t·directionY = planeY.
            float t = (planeY - originY) / directionY;
            x = originX + (directionX * t);
            z = originZ + (directionZ * t);
            return true;
        }
    }
}
