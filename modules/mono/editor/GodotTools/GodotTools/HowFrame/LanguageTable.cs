using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using static GodotTools.HowFrame.HowFrameProject;

namespace GodotTools.HowFrame
{
    /// <summary>
    /// Converts between the per-language JSON files read by the game and one CSV table per module
    /// (columns: key, then one per language), which is easier to translate in a spreadsheet.
    /// </summary>
    internal static class LanguageTable
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        public static Dictionary<string, string> ReadJson(string path)
            => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Disk(path))) ?? new();

        /// <summary>CSV → JSON. Returns the number of files written.</summary>
        public static int Import()
        {
            string directory = Disk(LanguageTableDir);
            if (!Directory.Exists(directory))
                return 0;

            int written = 0;
            foreach (string file in Directory.GetFiles(directory, "*.csv").OrderBy(f => f, StringComparer.Ordinal))
            {
                var rows = ParseCsv(File.ReadAllText(file));
                if (rows.Count == 0)
                    continue;
                string module = Path.GetFileNameWithoutExtension(file);
                var header = rows[0];
                for (int column = 1; column < header.Count; column++)
                {
                    string language = header[column].Trim();
                    if (language.Length == 0)
                        continue;
                    var texts = new Dictionary<string, string>();
                    foreach (var row in rows.Skip(1))
                    {
                        // An empty cell means "not translated": leave it out so that it is reported as missing.
                        if (row.Count > column && row[0].Trim() is { Length: > 0 } key && row[column].Length > 0)
                            texts[key] = row[column];
                    }
                    if (WriteIfChanged($"{LanguageDir}/{language}_{module}{LanguageSuffix}", JsonSerializer.Serialize(texts, JsonOptions) + "\n"))
                        written++;
                }
            }
            return written;
        }

        /// <summary>JSON → CSV. Returns the number of tables written.</summary>
        public static int Export()
        {
            int written = 0;
            foreach (var module in LanguageFiles().GroupBy(f => f.Module))
            {
                var languages = module.Select(f => (f.Language, Texts: ReadJson(f.Path))).ToList();
                var csv = new StringBuilder("key," + string.Join(",", languages.Select(l => Escape(l.Language))) + "\n");
                foreach (string key in languages.SelectMany(l => l.Texts.Keys).Distinct())
                    csv.Append(Escape(key) + "," + string.Join(",", languages.Select(l => Escape(l.Texts.GetValueOrDefault(key, "")))) + "\n");
                // The BOM makes Excel open the file as UTF-8.
                if (WriteIfChanged($"{LanguageTableDir}/{module.Key}.csv", csv.ToString(), bom: true))
                    written++;
            }
            // Godot would otherwise import CSV files as its own translation resources.
            if (written > 0)
                WriteIfChanged($"{LanguageTableDir}/.gdignore", "");
            return written;
        }

        private static string Escape(string value) =>
            value.AsSpan().IndexOfAny(",\"\n\r") < 0 ? value : "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

        internal static List<List<string>> ParseCsv(string text)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;

            void EndCell()
            {
                row.Add(cell.ToString());
                cell.Clear();
            }

            void EndRow()
            {
                EndCell();
                if (row.Any(c => c.Length > 0))
                    rows.Add(row);
                row = new List<string>();
            }

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c != '"')
                        cell.Append(c);
                    else if (i + 1 < text.Length && text[i + 1] == '"')
                        cell.Append(text[++i]);
                    else
                        quoted = false;
                }
                else if (c == '"')
                    quoted = true;
                else if (c == ',')
                    EndCell();
                else if (c == '\n')
                    EndRow();
                else if (c != '\r')
                    cell.Append(c);
            }
            if (cell.Length > 0 || row.Count > 0)
                EndRow();
            return rows;
        }
    }
}
