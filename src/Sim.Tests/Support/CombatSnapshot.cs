using System.IO;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Tests.Support
{
    /// <summary>Pomůcka: uložení světa do snapshotu a jeho načtení zpět (test „hash před == hash po“).</summary>
    public static class CombatSnapshot
    {
        /// <summary>Uloží svět do paměti a načte ho znovu se stejnou mapou.</summary>
        public static World RoundTrip(World world)
        {
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                world.WriteSnapshot(writer);
            }

            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            return World.ReadSnapshot(reader, world.Map);
        }
    }
}
