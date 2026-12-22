using System;
using Godot;
using Rts.Game.Logic;

namespace Rts.Game.View
{
    /// <summary>
    /// Dávka stejných tvarů (např. všechny válce) vykreslená jedním voláním GPU
    /// přes <see cref="MultiMesh"/>. Každá instance má vlastní polohu, velikost a barvu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Technika „instancing“: 1 600 jednotek jako 1 600 uzlů <c>MeshInstance3D</c>
    /// by znamenalo 1 600 vykreslovacích volání (draw calls) a 1 600 uzlů, které
    /// Godot každý snímek prochází. MultiMesh pošle GPU jeden tvar a pole
    /// transformací – jedno volání pro všechny.
    /// </para>
    /// <para>
    /// Data instancí se zapisují do jednoho pole <c>float</c> (<see cref="MultiMesh.Buffer"/>)
    /// a předávají najednou – rychlejší než volat <c>SetInstanceTransform</c> pro
    /// každou instanci zvlášť. Rozložení jedné instance (16 čísel): 12 čísel
    /// transformace po řádcích (báze + posun) a 4 čísla barvy RGBA.
    /// </para>
    /// <para>
    /// Kapacita jen roste (zdvojnásobením) – změna <see cref="MultiMesh.InstanceCount"/>
    /// znovu alokuje paměť na GPU, takže se nemá dít každý snímek. Kolik instancí
    /// se opravdu kreslí, určuje <see cref="MultiMesh.VisibleInstanceCount"/>.
    /// </para>
    /// </remarks>
    public sealed class ShapeBatch
    {
        /// <summary>Počet čísel na instanci: 12 (transformace 3D) + 4 (barva).</summary>
        private const int Stride = 16;

        /// <summary>Počáteční kapacita.</summary>
        private const int InitialCapacity = 64;

        private readonly MultiMesh multiMesh;
        private float[] buffer = new float[InitialCapacity * Stride];
        private int capacity = InitialCapacity;
        private int count;

        /// <summary>Vytvoří dávku a její uzel (přidej ho do scény přes <see cref="Node"/>).</summary>
        /// <param name="mesh">Tvar o rozměru 1 × 1 × 1 se středem v počátku.</param>
        /// <param name="material">Materiál; barvu instance bere z <c>COLOR</c> (vertex color).</param>
        public ShapeBatch(Mesh mesh, Material material)
        {
            multiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = mesh,
                InstanceCount = capacity,
                VisibleInstanceCount = 0,
            };
            Node = new MultiMeshInstance3D { Multimesh = multiMesh, MaterialOverride = material };
        }

        /// <summary>Uzel scény, který dávku kreslí.</summary>
        public MultiMeshInstance3D Node { get; }

        /// <summary>Začne nový snímek: zapomene všechny instance.</summary>
        public void Clear() => count = 0;

        /// <summary>
        /// Přidá kvádr / válec / kouli… natažený na rozměr <paramref name="size"/>
        /// se středem v <paramref name="center"/>.
        /// </summary>
        /// <param name="center">Střed.</param>
        /// <param name="size">Rozměr.</param>
        /// <param name="color">Barva.</param>
        /// <param name="slopeX">O kolik se plocha zvedá na jednotku ve směru X (kroužek na svahu).</param>
        /// <param name="slopeZ">Totéž ve směru Z.</param>
        /// <remarks>
        /// Sklon je ZKOSENÍ (shear), ne otočení: y' = y + slopeX·x + slopeZ·z. Půdorys tvaru
        /// se nezmění, takže kroužek dál přesně odpovídá koliznímu kruhu ve 2D.
        /// </remarks>
        public void Add(Vector3 center, Vector3 size, RgbColor color, float slopeX = 0, float slopeZ = 0)
        {
            if (count == capacity)
            {
                Grow();
            }

            int i = count * Stride;

            // Báze bez otočení = diagonální matice velikostí; řádky: (sx 0 0 px), (0 sy 0 py), (0 0 sz pz).
            buffer[i + 0] = size.X;
            buffer[i + 1] = 0;
            buffer[i + 2] = 0;
            buffer[i + 3] = center.X;
            buffer[i + 4] = slopeX * size.X;
            buffer[i + 5] = size.Y;
            buffer[i + 6] = slopeZ * size.Z;
            buffer[i + 7] = center.Y;
            buffer[i + 8] = 0;
            buffer[i + 9] = 0;
            buffer[i + 10] = size.Z;
            buffer[i + 11] = center.Z;
            buffer[i + 12] = color.R;
            buffer[i + 13] = color.G;
            buffer[i + 14] = color.B;
            buffer[i + 15] = 1f;
            count++;
        }

        /// <summary>Pošle instance na GPU. Volá se jednou po všech <see cref="Add"/>.</summary>
        public void Commit()
        {
            multiMesh.Buffer = buffer;
            multiMesh.VisibleInstanceCount = count;
        }

        private void Grow()
        {
            capacity *= 2;
            Array.Resize(ref buffer, capacity * Stride);
            multiMesh.InstanceCount = capacity;
        }
    }
}
