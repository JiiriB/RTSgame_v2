using System;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Rts.Sim.Tests
{
    /// <summary>
    /// Testy struktury projektu. Nehlídají herní logiku, ale architektonická
    /// pravidla z CLAUDE.md, která by se jinak dala nenápadně porušit.
    /// </summary>
    public class ProjectSetupTests
    {
        /// <summary>
        /// Ověřuje, že knihovna simulace NEODKAZUJE na žádné sestavení Godotu.
        ///
        /// Proč je to důležité: kdyby se do Sim dostal odkaz na GodotSharp,
        /// simulace by přestala jít spustit headless (testy, server) a hrozilo by,
        /// že se do ní dostane float matematika enginu → desync v multiplayeru.
        /// Odkaz se dá přidat jediným řádkem v .csproj, proto ho hlídá test.
        /// </summary>
        [Fact]
        public void SimAssembly_DoesNotReferenceGodot()
        {
            Assembly sim = typeof(SimAssembly).Assembly;

            string[] godotReferences = sim.GetReferencedAssemblies()
                .Select(reference => reference.Name ?? string.Empty)
                .Where(name => name.StartsWith("Godot", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            Assert.Empty(godotReferences);
        }

        /// <summary>
        /// Ověřuje, že testovací projekt opravdu načetl knihovnu simulace
        /// pod očekávaným názvem – tedy že odkaz Sim.Tests → Sim funguje.
        /// </summary>
        [Fact]
        public void SimAssembly_HasExpectedName()
        {
            Assert.Equal(SimAssembly.Name, typeof(SimAssembly).Assembly.GetName().Name);
        }
    }
}
