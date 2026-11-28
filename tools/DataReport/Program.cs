using System;
using System.IO;
using System.Text;
using Rts.Sim.Data;

namespace Rts.Tools.DataReport
{
    /// <summary>
    /// Vstupní bod nástroje DataReport: načte data a vypíše tabulky
    /// do konzole. Při chybě v datech vypíše všechny chyby a skončí kódem 1.
    /// </summary>
    internal static class Program
    {
        /// <summary>Návratový kód při chybě v datech.</summary>
        private const int ExitDataError = 1;

        /// <summary>
        /// Spustí nástroj. Nepovinný argument = cesta ke složce s daty;
        /// bez něj se hledá <c>data/</c> směrem nahoru od aktuální složky.
        /// </summary>
        private static int Main(string[] args)
        {
            // Čeština v konzoli Windows (jinak by se vypsaly otazníky).
            Console.OutputEncoding = Encoding.UTF8;

            string dataDirectory = args.Length > 0 ? args[0] : FindDataDirectory();
            try
            {
                GameData data = GameDataLoader.Load(dataDirectory);
                Console.WriteLine(MarkdownReport.Build(data));
                return 0;
            }
            catch (GameDataException exception)
            {
                Console.Error.WriteLine(exception.Message);
                return ExitDataError;
            }
        }

        /// <summary>Najde složku <c>data/</c> vedle <c>project.godot</c> směrem nahoru.</summary>
        private static string FindDataDirectory()
        {
            DirectoryInfo? directory = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "project.godot")))
                {
                    return Path.Combine(directory.FullName, "data");
                }

                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException("Nenalezen kořen repozitáře (project.godot). Zadej cestu k datům jako argument.");
        }
    }
}
