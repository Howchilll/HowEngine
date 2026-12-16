using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace HowFrame
{
    /// <summary>
    /// 资源加载助手：
    /// 1. ImportAsset / ImportText - 读取 res://StreamingAssets 下的原始文件
    /// 2. LoadAsset / AddressAsset - 按路径同步 / 异步加载单个资源
    /// 3. LoadLabelsAsync - 按标签批量异步加载并缓存，之后用 AddressableGet 按文件名取
    /// 标签就是资源根目录（默认 res://GameRes，可用项目设置 howframe/assets/root 修改）下的子文件夹名，不需要额外登记。
    /// </summary>
    public static class AssetAssistant
    {
        public const string StreamingRoot = "res://StreamingAssets";
        public const string RootSetting = "howframe/assets/root";

        public static string GameResRoot { get; } =
            ProjectSettings.GetSetting(RootSetting, "res://GameRes").AsString().TrimEnd('/');

        // 脚本由程序集提供，不进资源缓存
        private static readonly HashSet<string> SkippedExtensions = new(StringComparer.OrdinalIgnoreCase)
            { "cs", "gd", "gdextension", "gdshaderinc" };

        #region StreamingAssets / 单个资源

        /// <summary>读取 StreamingAssets 下的文本；不存在时返回 null 并警告</summary>
        public static string ImportText(string relativePath)
        {
            string path = StreamingPath(relativePath);
            if (Godot.FileAccess.FileExists(path)) return Godot.FileAccess.GetFileAsString(path).TrimStart('﻿');
            HowLog.Warning($"AssetAssistant: 文件不存在 {path}");
            return null;
        }

        /// <summary>读取 StreamingAssets 下的资源，支持所有能被 Godot 识别的类型</summary>
        public static Task<T> ImportAsset<T>(string relativePath) where T : Resource => AddressAsset<T>(StreamingPath(relativePath));

        private static string StreamingPath(string relativePath) =>
            relativePath.Contains("://") ? relativePath : $"{StreamingRoot}/{relativePath}";

        /// <summary>同步加载</summary>
        public static T LoadAsset<T>(string path) where T : Resource => ResourceLoader.Load<T>(path);

        /// <summary>后台线程加载，不卡主线程</summary>
        public static async Task<T> AddressAsset<T>(string path) where T : Resource => await LoadThreaded(path, null) as T;

        private static async Task<Resource> LoadThreaded(string path, Action<float> onProgress)
        {
            if (!ResourceLoader.Exists(path))
            {
                HowLog.Error($"AssetAssistant: 资源不存在 {path}");
                return null;
            }

            var error = ResourceLoader.LoadThreadedRequest(path);
            if (error != Error.Ok)
            {
                HowLog.Error($"AssetAssistant: 加载失败 {path}（{error}）");
                return null;
            }

            var progress = new Godot.Collections.Array();
            while (true)
            {
                var status = ResourceLoader.LoadThreadedGetStatus(path, progress);
                if (status == ResourceLoader.ThreadLoadStatus.Loaded) return ResourceLoader.LoadThreadedGet(path);
                if (status != ResourceLoader.ThreadLoadStatus.InProgress)
                {
                    HowLog.Error($"AssetAssistant: 加载失败 {path}（{status}）");
                    return null;
                }
                if (progress.Count > 0) onProgress?.Invoke(progress[0].AsSingle());
                await HowRoot.NextFrame();
            }
        }

        #endregion

        #region 标签加载 + 缓存

        // 同一资源名可能同时属于多个标签；所有归属标签都卸载后才移出缓存
        private static readonly Dictionary<string, Resource> Cache = new();
        private static readonly Dictionary<string, HashSet<string>> KeyOwners = new();
        private static readonly HashSet<string> Loaded = new();
        private static readonly Dictionary<string, Task> Loading = new();

        public static bool HasLabel(string label) => DirAccess.DirExistsAbsolute($"{GameResRoot}/{label}");
        public static bool IsLabelLoaded(string label) => Loaded.Contains(label);
        public static IEnumerable<string> LoadedLabels => Loaded;
        public static IEnumerable<string> LoadingLabels => Loading.Keys;
        public static int CachedCount => Cache.Count;

        /// <summary>遍历缓存：资源名、资源、归属标签</summary>
        public static IEnumerable<(string key, Resource asset, IReadOnlyCollection<string> labels)> CacheEntries()
            => Cache.Select(pair => (pair.Key, pair.Value, (IReadOnlyCollection<string>)KeyOwners[pair.Key]));

        /// <summary>列出标签下的全部资源路径（含子文件夹），导出后同样有效</summary>
        public static List<string> ListLabel(string label)
        {
            var result = new List<string>();
            Collect($"{GameResRoot}/{label}", result);
            result.Sort(StringComparer.Ordinal); // 引擎返回的顺序不固定
            return result;
        }

        private static void Collect(string directory, List<string> result)
        {
            foreach (string entry in ResourceLoader.ListDirectory(directory))
            {
                string path = $"{directory}/{entry}";
                if (entry.EndsWith('/')) Collect(path.TrimEnd('/'), result);
                else if (!SkippedExtensions.Contains(entry.GetExtension())) result.Add(path);
            }
        }

        public static Task LoadLabelsAsync(params string[] labels) => LoadLabelsAsync(null, null, labels);

        /// <summary>批量加载标签，已加载或正在加载的不会重复加载。onProgress 回调 0~1 的总体进度。</summary>
        public static async Task LoadLabelsAsync(Action onComplete, Action<float> onProgress, params string[] labels)
        {
            var list = (labels ?? Array.Empty<string>()).Where(l => !string.IsNullOrEmpty(l)).Distinct().ToList();
            for (int i = 0; i < list.Count; i++)
            {
                int index = i;
                await LoadLabelAsync(list[i], p => onProgress?.Invoke((index + p) / list.Count));
            }
            onProgress?.Invoke(1f);
            onComplete?.Invoke();
        }

        private static Task LoadLabelAsync(string label, Action<float> onProgress)
        {
            if (Loaded.Contains(label)) return Task.CompletedTask;
            if (Loading.TryGetValue(label, out var loading)) return loading;
            var task = LoadLabelCore(label, onProgress);
            if (!task.IsCompleted) Loading[label] = task;
            return task;
        }

        private static async Task LoadLabelCore(string label, Action<float> onProgress)
        {
            try
            {
                var paths = ListLabel(label);
                if (paths.Count == 0) HowLog.Warning($"AssetAssistant: 标签 {label} 下没有资源（{GameResRoot}/{label}）");
                for (int i = 0; i < paths.Count; i++)
                {
                    int index = i;
                    var asset = await LoadThreaded(paths[i], p => onProgress?.Invoke((index + p) / paths.Count));
                    if (asset != null) AddToCache(label, Path.GetFileNameWithoutExtension(paths[i]), asset);
                    onProgress?.Invoke((i + 1f) / paths.Count);
                }
                Loaded.Add(label);
            }
            catch (Exception e)
            {
                HowLog.Error($"加载标签 {label} 失败: {e}");
            }
            finally
            {
                Loading.Remove(label);
            }
        }

        private static void AddToCache(string label, string key, Resource asset)
        {
            if (!Cache.TryGetValue(key, out var existing))
            {
                Cache[key] = asset;
                KeyOwners[key] = new HashSet<string> { label };
            }
            else if (existing == asset)
            {
                KeyOwners[key].Add(label);
            }
            else
            {
                HowLog.Warning($"资源重名: {asset.ResourcePath} 与 {existing.ResourcePath}，按名字只能取到后者");
            }
        }

        /// <summary>卸载标签，把只属于这些标签的资源移出缓存；没有其他引用时引擎会释放它们</summary>
        public static void ReleaseLabels(params string[] labels)
        {
            foreach (string label in labels)
            {
                if (!Loaded.Remove(label)) continue;
                foreach (string key in KeyOwners.Keys.ToList())
                {
                    if (!KeyOwners[key].Remove(label) || KeyOwners[key].Count > 0) continue;
                    KeyOwners.Remove(key);
                    Cache.Remove(key);
                }
            }
        }

        public static void ReleaseAll() => ReleaseLabels(Loaded.ToArray());

        /// <summary>按文件名（不带扩展名）从缓存取资源</summary>
        public static T AddressableGet<T>(string name) where T : Resource
        {
            if (TryAddressableGet<T>(name, out var asset)) return asset;
            HowLog.Warning($"AssetAssistant: 缓存里没有 {typeof(T).Name} 资源 {name}");
            return null;
        }

        /// <summary>从缓存取资源，取不到时不打警告</summary>
        public static bool TryAddressableGet<T>(string name, out T asset) where T : Resource
        {
            asset = name != null && Cache.TryGetValue(name, out var resource) ? resource as T : null;
            return asset != null;
        }

        #endregion
    }
}
