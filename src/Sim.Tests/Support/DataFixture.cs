using System;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rts.Sim.Data;
using Xunit;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Kopie skutečných herních dat v dočasné složce, kterou může test
    /// libovolně „rozbít“ a ověřit, že validace chybu najde. Po testu se
    /// složka smaže (<see cref="Dispose"/>).
    /// </summary>
    /// <remarks>
    /// Princip: začínáme z platných dat a měníme JEDNU věc. Když test selže,
    /// je jasné proč – na rozdíl od ručně psaných minimálních dat, kde by
    /// chyba mohla být kdekoli.
    /// </remarks>
    public sealed class DataFixture : IDisposable
    {
        private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
        {
            WriteIndented = true,

            // Čeština v souborech zůstane čitelná (ne \u010D…).
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        /// <summary>Zkopíruje <c>data/</c> do nové dočasné složky.</summary>
        public DataFixture()
        {
            RootPath = Path.Combine(Path.GetTempPath(), "rts-data-test-" + Guid.NewGuid().ToString("N"));
            CopyDirectory(RepoPaths.DataDirectory, RootPath);
        }

        /// <summary>Složka s kopií dat (předává se do <see cref="GameDataLoader.Load"/>).</summary>
        public string RootPath { get; }

        /// <summary>Upraví JSON soubor (cesta relativně k <c>data/</c>).</summary>
        public void Edit(string relativePath, Action<JsonObject> edit)
        {
            string path = FullPath(relativePath);
            JsonObject root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            edit(root);
            File.WriteAllText(path, root.ToJsonString(WriteOptions));
        }

        /// <summary>Nahradí v souboru text <paramref name="oldText"/> (musí se v něm vyskytovat).</summary>
        public void Replace(string relativePath, string oldText, string newText)
        {
            string path = FullPath(relativePath);
            string content = File.ReadAllText(path);
            Assert.Contains(oldText, content);
            File.WriteAllText(path, content.Replace(oldText, newText, StringComparison.Ordinal));
        }

        /// <summary>Zapíše soubor s daným obsahem (vytvoří i složky).</summary>
        public void Write(string relativePath, string content)
        {
            string path = FullPath(relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        /// <summary>Smaže soubor.</summary>
        public void Delete(string relativePath) => File.Delete(FullPath(relativePath));

        /// <summary>Načte data; očekává úspěch.</summary>
        public GameData Load() => GameDataLoader.Load(RootPath);

        /// <summary>Načte data; očekává <see cref="GameDataException"/> a vrátí ji.</summary>
        public GameDataException LoadExpectingErrors()
        {
            return Assert.Throws<GameDataException>(() => GameDataLoader.Load(RootPath));
        }

        /// <summary>
        /// Načte data, očekává chybu a ověří, že aspoň jedna chybová hláška
        /// obsahuje VŠECHNY zadané úryvky (soubor, pole, popis).
        /// </summary>
        public GameDataException AssertError(params string[] fragments)
        {
            GameDataException exception = LoadExpectingErrors();
            bool found = exception.Errors.Any(error => fragments.All(f => error.Contains(f, StringComparison.Ordinal)));
            Assert.True(found, "Očekávaná chyba [" + string.Join(" + ", fragments) + "] nenalezena v:\n" + exception.Message);
            return exception;
        }

        /// <summary>Smaže dočasnou složku.</summary>
        public void Dispose()
        {
            if (Directory.Exists(RootPath))
            {
                Directory.Delete(RootPath, recursive: true);
            }
        }

        private static void CopyDirectory(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source))
            {
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
            }

            foreach (string directory in Directory.GetDirectories(source))
            {
                CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
            }
        }

        private string FullPath(string relativePath) => Path.Combine(RootPath, relativePath);
    }
}
