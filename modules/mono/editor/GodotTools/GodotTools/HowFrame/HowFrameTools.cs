using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using GodotTools.Build;
using GodotTools.Internals;
using static GodotTools.HowFrame.HowFrameProject;

namespace GodotTools.HowFrame
{
    /// <summary>
    /// Project > Tools > HowFrame. Also available from the command line, for CI:
    /// <c>HowEngine --headless --editor --path PROJECT -- --howframe=generate,check</c>
    /// </summary>
    internal static class HowFrameTools
    {
        private const string CommandLineOption = "--howframe=";

        private enum Item { Generate, ExportCsv, Check, Setup }

        private static bool _ready;

        public static void Install(EditorPlugin plugin)
        {
            var menu = new PopupMenu { Name = "HowFrameTools" };
            menu.AddItem(T("生成代码与语言文件", "Generate code and language files"), (int)Item.Generate);
            menu.AddItem(T("检查项目", "Check project"), (int)Item.Check);
            menu.AddSeparator();
            menu.AddItem(T("语言 JSON 导出为 CSV 表格", "Export language JSON to CSV"), (int)Item.ExportCsv);
            menu.AddItem(T("创建推荐目录结构", "Create recommended folders"), (int)Item.Setup);
            menu.IdPressed += id => Run((Item)id);
            plugin.AddToolSubmenuItem("HowFrame", menu);

            if (File.Exists(GodotSharpDirs.ProjectCsProjPath))
                NuGetSource.Ensure();
            BuildManager.BuildStarted += OnBuildStarted;

            string? option = Godot.OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(CommandLineOption, StringComparison.Ordinal));
            // Scenes can only be loaded once the first file system scan has imported everything.
            var fileSystem = EditorInterface.Singleton.GetResourceFilesystem();
            void WaitForScan()
            {
                if (fileSystem.IsScanning() || fileSystem.GetFilesystem() == null)
                    return;
                plugin.GetTree().ProcessFrame -= WaitForScan;
                _ready = true;
                if (option != null)
                    RunCommandLine(option[CommandLineOption.Length..]);
            }
            // The plugin is enabled before it enters the tree.
            Callable.From(() => plugin.GetTree().ProcessFrame += WaitForScan).CallDeferred();
        }

        /// <summary>Once a project uses generated code, keep it up to date on every build.</summary>
        private static void OnBuildStarted(BuildInfo _)
        {
            NuGetSource.Ensure();
            if (!_ready || !Directory.Exists(Disk(OutputRoot)))
                return;
            try
            {
                LanguageTable.Import();
                CodeGenerator.GenerateAll();
            }
            catch (Exception e)
            {
                GD.PushError($"HowFrame: {e}");
            }
        }

        private static void RunCommandLine(string commands)
        {
            int exitCode = 0;
            foreach (string command in commands.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!Enum.TryParse(command, ignoreCase: true, out Item item))
                {
                    GD.PrintErr($"HowFrame: unknown command {command}. Available: {string.Join(", ", Enum.GetNames<Item>())}");
                    exitCode = 1;
                }
                else if (!Run(item, commandLine: true))
                    exitCode = 1;
            }
            EditorInterface.Singleton.GetBaseControl().GetTree().Quit(exitCode);
        }

        private static bool Run(Item item, bool commandLine = false)
        {
            bool ok = true;
            string message;
            try
            {
                switch (item)
                {
                    case Item.Generate:
                        int texts = LanguageTable.Import(), files = CodeGenerator.GenerateAll();
                        message = T($"已更新 {texts} 个语言文件、{files} 个代码文件", $"Updated {texts} language files and {files} code files");
                        break;
                    case Item.ExportCsv:
                        int tables = LanguageTable.Export();
                        message = T($"已更新 {tables} 个表格，位于 {LanguageTableDir}", $"Updated {tables} tables in {LanguageTableDir}");
                        break;
                    case Item.Setup:
                        message = Setup();
                        break;
                    default:
                        List<string> problems = Doctor.Run();
                        ok = problems.Count == 0;
                        message = ok ? T("没有发现问题", "No problems found")
                            : T($"发现 {problems.Count} 个问题:\n", $"{problems.Count} problems found:\n") + string.Join("\n", problems);
                        break;
                }
            }
            catch (Exception e)
            {
                ok = false;
                message = e.ToString();
            }

            if (ok)
                GD.Print("HowFrame: " + message);
            else
                GD.PushError("HowFrame: " + message);

            if (!commandLine)
            {
                EditorInterface.Singleton.GetResourceFilesystem().Scan();
                GodotSharpEditor.Instance.ShowErrorDialog(message, "HowFrame");
            }
            return ok;
        }

        private static string Setup()
        {
            foreach (string label in new[] { "UI", "Audio", "Prefab" })
                Directory.CreateDirectory(Disk($"{AssetRoot}/{label}"));
            if (!LanguageFiles().Any())
            {
                WriteIfChanged($"{LanguageDir}/Chinese_UI{LanguageSuffix}", "{\n  \"Start\": \"开始游戏\"\n}\n");
                WriteIfChanged($"{LanguageDir}/English_UI{LanguageSuffix}", "{\n  \"Start\": \"Start\"\n}\n");
            }
            CodeGenerator.GenerateAll();
            return T($"已创建 {AssetRoot} 和 {LanguageDir}", $"Created {AssetRoot} and {LanguageDir}");
        }
    }
}
