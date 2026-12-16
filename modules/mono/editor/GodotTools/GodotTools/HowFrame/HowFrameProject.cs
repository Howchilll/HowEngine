using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Godot;

namespace GodotTools.HowFrame
{
    /// <summary>Paths and small helpers shared by the HowFrame editor tools.</summary>
    internal static class HowFrameProject
    {
        public const string OutputRoot = "res://HowGen";
        public const string LanguageDir = "res://StreamingAssets/Languages";
        public const string LanguageTableDir = "res://Config/Languages";
        public const string LanguageSuffix = "_Lang.json";

        public static string AssetRoot =>
            ProjectSettings.GetSetting("howframe/assets/root", "res://GameRes").AsString().TrimEnd('/');

        public static bool IsChinese =>
            ((string)EditorInterface.Singleton.GetEditorLanguage()).StartsWith("zh", StringComparison.Ordinal);

        /// <summary>Editor text in Chinese or English, following the editor language.</summary>
        public static string T(string chinese, string english) => IsChinese ? chinese : english;

        public static string Disk(string path) => ProjectSettings.GlobalizePath(path);

        public static IEnumerable<string> Labels() => Directory.Exists(Disk(AssetRoot))
            ? DirAccess.GetDirectoriesAt(AssetRoot).OrderBy(d => d, StringComparer.Ordinal)
            : Enumerable.Empty<string>();

        /// <summary>Resource files under a folder, recursively. Scripts and import metadata are skipped.</summary>
        public static IEnumerable<string> Assets(string directory)
        {
            foreach (string file in DirAccess.GetFilesAt(directory).OrderBy(f => f, StringComparer.Ordinal))
            {
                if (file.GetExtension() is "import" or "uid" or "cs" or "gd" or "gdshaderinc" or "gdextension" or "md" or "txt" or "gdignore")
                    continue;
                yield return $"{directory}/{file}";
            }
            foreach (string child in DirAccess.GetDirectoriesAt(directory).OrderBy(d => d, StringComparer.Ordinal))
                foreach (string file in Assets($"{directory}/{child}"))
                    yield return file;
        }

        public static IEnumerable<(string Language, string Module, string Path)> LanguageFiles()
        {
            if (!Directory.Exists(Disk(LanguageDir)))
                yield break;
            foreach (string file in DirAccess.GetFilesAt(LanguageDir).OrderBy(f => f, StringComparer.Ordinal))
            {
                if (!file.EndsWith(LanguageSuffix, StringComparison.Ordinal))
                    continue;
                string[] parts = file[..^LanguageSuffix.Length].Split('_', 2);
                if (parts.Length == 2)
                    yield return (parts[0], parts[1], $"{LanguageDir}/{file}");
            }
        }

        /// <summary>Turns any name into a valid C# identifier.</summary>
        public static string Identifier(string name)
        {
            var result = new StringBuilder();
            foreach (char c in name)
                result.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
            if (result.Length == 0 || char.IsDigit(result[0]))
                result.Insert(0, '_');
            return result.ToString();
        }

        /// <summary>Writes the file only when its content changes, so nothing is rebuilt needlessly.</summary>
        public static bool WriteIfChanged(string path, string content, bool bom = false)
        {
            string disk = Disk(path);
            content = content.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (File.Exists(disk) && File.ReadAllText(disk).Replace("\r\n", "\n", StringComparison.Ordinal) == content)
                return false;
            Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
            File.WriteAllText(disk, content, new UTF8Encoding(bom));
            return true;
        }
    }
}
