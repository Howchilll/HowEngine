using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Godot;
using GodotTools.Internals;

namespace GodotTools.HowFrame
{
    /// <summary>
    /// HowEngine's C# packages are not on nuget.org. Keeps a "HowEngine" package source in the project's
    /// NuGet.config that points to the packages shipped next to the running editor, so that both the editor
    /// and external IDEs can restore the project. All other entries of the file are left untouched.
    /// </summary>
    internal static class NuGetSource
    {
        private const string SourceName = "HowEngine";

        public static void Ensure()
        {
            try
            {
                string packages = Path.GetFullPath(Path.Combine(GodotSharpDirs.DataEditorToolsDir, "nupkgs"));
                if (!Directory.Exists(packages))
                    return;

                string directory = Path.GetDirectoryName(GodotSharpDirs.ProjectSlnPath)!;
                // NuGet file names are case-insensitive on Windows only.
                string file = Directory.Exists(directory)
                    ? Directory.GetFiles(directory).FirstOrDefault(f =>
                        Path.GetFileName(f).Equals("nuget.config", StringComparison.OrdinalIgnoreCase))
                      ?? Path.Combine(directory, "NuGet.config")
                    : Path.Combine(directory, "NuGet.config");

                var document = File.Exists(file) ? XDocument.Load(file) : new XDocument(new XElement("configuration"));
                var sources = document.Root!.Element("packageSources");
                if (sources == null)
                    document.Root.Add(sources = new XElement("packageSources"));

                var entry = sources.Elements("add").FirstOrDefault(e => (string?)e.Attribute("key") == SourceName);
                if (entry != null && (string?)entry.Attribute("value") == packages)
                    return;

                if (entry == null)
                    sources.Add(entry = new XElement("add", new XAttribute("key", SourceName)));
                entry.SetAttributeValue("value", packages);
                Directory.CreateDirectory(directory);
                document.Save(file);
            }
            catch (Exception e)
            {
                GD.PushError($"Cannot update NuGet.config: {e.Message}");
            }
        }
    }
}
