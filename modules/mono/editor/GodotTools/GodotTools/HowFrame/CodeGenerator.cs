using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Godot;
using static GodotTools.HowFrame.HowFrameProject;

namespace GodotTools.HowFrame
{
    /// <summary>
    /// Generates C# into res://HowGen:
    /// - HowEnums.cs: type-safe names of panels, languages, language modules and assets;
    /// - UI/*.View.cs: for each panel scene, typed access to the nodes marked "Access as Unique Name" (%)
    ///   and partial methods for their main signal.
    /// </summary>
    internal static class CodeGenerator
    {
        private const string Header = "// 由 HowFrame 编辑器工具生成，请勿手动修改（项目 > 工具 > HowFrame > 生成代码）\n";

        public static int GenerateAll()
        {
            int written = WriteIfChanged($"{OutputRoot}/HowEnums.cs", BuildEnums()) ? 1 : 0;
            return written + GenerateViews();
        }

        private static string BuildEnums()
        {
            var code = new StringBuilder(Header + "namespace HowEnum\n{\n");
            var languages = LanguageFiles().ToList();
            AppendEnum(code, "UINameEnum", "面板场景名", Panels().Select(p => p.Name));
            AppendEnum(code, "LangTypeEnum", "语言", languages.Select(l => l.Language));
            AppendEnum(code, "LangModuleEnum", "语言模块", languages.Select(l => l.Module));

            code.Append("    /// <summary>资源名，按标签（资源根目录下的文件夹）分组</summary>\n    public static class AssetName\n    {\n");
            bool first = true;
            foreach (string label in Labels())
            {
                if (!first)
                    code.Append('\n');
                first = false;
                code.Append($"        public static class {Identifier(label)}\n        {{\n            public const string Label = \"{label}\";\n");
                var used = new HashSet<string> { "Label", Identifier(label) };
                foreach (string name in Assets($"{AssetRoot}/{label}").Select(a => Path.GetFileNameWithoutExtension(a)).Distinct())
                {
                    string identifier = Identifier(name);
                    while (!used.Add(identifier))
                        identifier += "_";
                    code.Append($"            public const string {identifier} = \"{name}\";\n");
                }
                code.Append("        }\n");
            }
            return code.Append("    }\n}\n").ToString();
        }

        private static void AppendEnum(StringBuilder code, string name, string summary, IEnumerable<string> values)
        {
            code.Append($"    /// <summary>{summary}</summary>\n    public static class {name}\n    {{\n        public class Tag {{ }}\n\n");
            foreach (string value in values.Distinct().OrderBy(v => v, StringComparer.Ordinal))
                code.Append($"        public static readonly EnumKey<Tag> {Identifier(value)} = new(\"{value}\");\n");
            code.Append("    }\n\n");
        }

        /// <summary>Scenes under the asset root whose root node has a C# script deriving from PanelBase.</summary>
        public static IEnumerable<(string Name, string ScenePath, string ScriptPath)> Panels()
        {
            foreach (string path in Labels().SelectMany(l => Assets($"{AssetRoot}/{l}")).Where(p => p.GetExtension() is "tscn" or "scn"))
            {
                if (GD.Load<PackedScene>(path)?.GetState() is not { } state || state.GetNodeCount() == 0)
                    continue;
                for (int i = 0; i < state.GetNodePropertyCount(0); i++)
                {
                    if (state.GetNodePropertyName(0, i) != "script")
                        continue;
                    string script = state.GetNodePropertyValue(0, i).As<Script>()?.ResourcePath ?? "";
                    if (script.GetExtension() == "cs" && File.Exists(Disk(script)) &&
                        Regex.IsMatch(File.ReadAllText(Disk(script)), @"partial\s+class\s+\w+\s*:\s*[\w.]*PanelBase\b"))
                        yield return (Path.GetFileNameWithoutExtension(path), path, script);
                }
            }
        }

        private static int GenerateViews()
        {
            int written = 0;
            var current = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var panel in Panels())
            {
                string source = File.ReadAllText(Disk(panel.ScriptPath));
                string className = Regex.Match(source, @"partial\s+class\s+(\w+)\s*:\s*[\w.]*PanelBase\b").Groups[1].Value;
                string ns = Regex.Match(source, @"^\s*namespace\s+([\w.]+)", RegexOptions.Multiline).Groups[1].Value;
                string output = $"{OutputRoot}/UI/{className}.View.cs";
                current.Add(Path.GetFileName(output));

                var root = GD.Load<PackedScene>(panel.ScenePath).Instantiate();
                try
                {
                    if (WriteIfChanged(output, BuildView(root, className, ns, panel.ScenePath)))
                        written++;
                }
                finally
                {
                    root.Free();
                }
            }

            // Drop the views of deleted panels: they would no longer compile.
            string directory = Disk($"{OutputRoot}/UI");
            if (Directory.Exists(directory))
            {
                foreach (string file in Directory.GetFiles(directory, "*.View.cs").Where(f => !current.Contains(Path.GetFileName(f))))
                {
                    File.Delete(file);
                    File.Delete(file + ".uid");
                    written++;
                }
            }
            return written;
        }

        private static string BuildView(Node root, string className, string ns, string scenePath)
        {
            var fields = new StringBuilder();
            var binds = new StringBuilder();
            var methods = new StringBuilder();
            foreach (var node in UniqueNodes(root, root))
            {
                string name = Identifier(node.Name);
                string type = TypeName(node);
                fields.Append($"    private {type} {name};\n");
                binds.Append($"        {name} = GetNode<{type}>(\"%{node.Name}\");\n");
                var (signal, method, parameters, arguments) = node switch
                {
                    OptionButton => ("ItemSelected", "Selected", "long index", "index"),
                    CheckBox or CheckButton => ("Toggled", "Toggled", "bool on", "on"),
                    BaseButton => ("Pressed", "Pressed", "", ""),
                    Slider or SpinBox => ("ValueChanged", "Changed", "double value", "value"),
                    LineEdit => ("TextSubmitted", "Submitted", "string text", "text"),
                    _ => ("", "", "", ""),
                };
                if (signal.Length == 0)
                    continue;
                string parameterNames = arguments.Length == 0 ? "()" : arguments;
                binds.Append($"        {name}.{signal} += {parameterNames} => On{name}{method}({arguments});\n");
                methods.Append($"    partial void On{name}{method}({parameters});\n");
            }

            var code = new StringBuilder(Header + $"// 场景: {scenePath}\n// 在场景里给节点勾选“作为唯一名称访问”(%)，就会出现在这里\nusing Godot;\n\n");
            if (ns.Length > 0)
                code.Append($"namespace {ns};\n\n");
            code.Append($"partial class {className}\n{{\n{fields}");
            code.Append($"\n    protected override void BindView()\n    {{\n{binds}    }}\n");
            if (methods.Length > 0)
                code.Append('\n').Append(methods);
            return code.Append("}\n").ToString();
        }

        private static IEnumerable<Node> UniqueNodes(Node node, Node root)
        {
            foreach (var child in node.GetChildren())
            {
                if (child.Owner == root && child.UniqueNameInOwner)
                    yield return child;
                foreach (var nested in UniqueNodes(child, root))
                    yield return nested;
            }
        }

        private static string TypeName(Node node)
        {
            // A scripted node is exposed as its own class when that class is registered with [GlobalClass].
            if (node.GetScript().As<Script>() is { } script && script.ResourcePath.GetExtension() == "cs" && script.GetGlobalName() is { IsEmpty: false } name)
                return name;
            // The C# wrapper's name can differ from the engine's class name (GPUParticles2D is GpuParticles2D).
            var type = node.GetType();
            while (type.Assembly != typeof(Node).Assembly)
                type = type.BaseType!;
            return type.Name;
        }
    }
}
