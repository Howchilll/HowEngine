using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using static GodotTools.HowFrame.HowFrameProject;

namespace GodotTools.HowFrame
{
    /// <summary>Checks the project for mistakes that would otherwise only show up at run time.</summary>
    internal static class Doctor
    {
        public static List<string> Run()
        {
            var problems = new List<string>();
            CheckAssets(problems);
            var texts = CheckLanguages(problems);
            CheckPanels(problems, texts);
            return problems;
        }

        private static void CheckAssets(List<string> problems)
        {
            if (!Directory.Exists(Disk(AssetRoot)))
            {
                problems.Add(T($"资源根目录不存在: {AssetRoot}", $"Asset root does not exist: {AssetRoot}"));
                return;
            }
            foreach (string file in Assets(AssetRoot).Where(f => f[(AssetRoot.Length + 1)..].IndexOf('/', StringComparison.Ordinal) < 0))
                problems.Add(T($"资源没有放进标签文件夹，按标签加载不到: {file}", $"Asset is not inside a label folder: {file}"));
            foreach (var group in Labels().SelectMany(l => Assets($"{AssetRoot}/{l}")).GroupBy(a => Path.GetFileNameWithoutExtension(a)).Where(g => g.Count() > 1))
                problems.Add(T($"资源重名，按名字只能取到一个: {string.Join(", ", group)}", $"Duplicate asset name: {string.Join(", ", group)}"));
        }

        private static Dictionary<string, HashSet<string>> CheckLanguages(List<string> problems)
        {
            var all = new Dictionary<string, HashSet<string>>();
            var files = LanguageFiles().ToList();
            if (files.Count > 0 && files.All(f => f.Language != "English"))
                problems.Add(T("没有 English 语言文件，找不到系统语言时无法回退", "No English language files to fall back to"));

            foreach (var module in files.GroupBy(f => f.Module))
            {
                var keys = new Dictionary<string, HashSet<string>>();
                foreach (var file in module)
                {
                    try
                    {
                        keys[file.Language] = LanguageTable.ReadJson(file.Path).Keys.ToHashSet();
                    }
                    catch (Exception e)
                    {
                        problems.Add(T($"语言文件格式错误: {file.Path}（{e.Message}）", $"Invalid language file: {file.Path} ({e.Message})"));
                    }
                }
                all[module.Key] = keys.Values.SelectMany(k => k).ToHashSet();
                foreach (string language in files.Select(f => f.Language).Distinct())
                {
                    var missing = all[module.Key].Except(keys.GetValueOrDefault(language) ?? new()).ToList();
                    if (missing.Count > 0)
                        problems.Add(T($"语言 {language} 的 {module.Key} 模块缺少 {missing.Count} 条: {string.Join(", ", missing.Take(10))}",
                            $"{language}/{module.Key} lacks {missing.Count} keys: {string.Join(", ", missing.Take(10))}"));
                }
            }
            return all;
        }

        private static void CheckPanels(List<string> problems, Dictionary<string, HashSet<string>> texts)
        {
            foreach (string path in Labels().SelectMany(l => Assets($"{AssetRoot}/{l}")).Where(p => p.GetExtension() == "tscn"))
            {
                if (GD.Load<PackedScene>(path)?.GetState() is not { } state)
                {
                    problems.Add(T($"场景无法加载: {path}", $"Cannot load scene: {path}"));
                    continue;
                }
                for (int node = 0; node < state.GetNodeCount(); node++)
                {
                    for (int i = 0; i < state.GetNodePropertyCount(node); i++)
                    {
                        if (state.GetNodePropertyName(node, i) != "metadata/lang")
                            continue;
                        string value = state.GetNodePropertyValue(node, i).AsString();
                        string[] parts = value.Contains('/', StringComparison.Ordinal) ? value.Split('/', 2) : new[] { "UI", value };
                        if (!texts.TryGetValue(parts[0], out var keys) || !keys.Contains(parts[1]))
                            problems.Add(T($"{path} 的 {state.GetNodePath(node)} 使用了不存在的文本 {parts[0]}/{parts[1]}",
                                $"{path}: {state.GetNodePath(node)} uses unknown text {parts[0]}/{parts[1]}"));
                    }
                }
            }
        }
    }
}
