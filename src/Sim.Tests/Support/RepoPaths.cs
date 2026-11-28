using System;
using System.IO;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Cesty v repozitáři pro testy. Kořen se hledá podle souboru
    /// <c>project.godot</c> směrem nahoru od složky s testovacím DLL –
    /// testy tak fungují odkudkoli (příkazová řádka, IDE, CI).
    /// </summary>
    public static class RepoPaths
    {
        /// <summary>Soubor, podle kterého se pozná kořen repozitáře.</summary>
        private const string RootMarkerFile = "project.godot";

        private static readonly Lazy<string> Root = new Lazy<string>(FindRoot);

        /// <summary>Kořen repozitáře.</summary>
        public static string RepositoryRoot => Root.Value;

        /// <summary>Složka <c>data/</c> se skutečnými herními daty.</summary>
        public static string DataDirectory => Path.Combine(Root.Value, "data");

        private static string FindRoot()
        {
            DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, RootMarkerFile)))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            throw new InvalidOperationException("Kořen repozitáře (" + RootMarkerFile + ") nenalezen.");
        }
    }
}
