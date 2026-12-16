using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using HowEnum;

namespace HowFrame
{
    /// <summary>
    /// 多语言：按 语种 × 模块 加载 res://StreamingAssets/Languages/{语种}_{模块}_Lang.json。
    /// 有哪些语种和模块由文件名决定，增加语言只需要加文件。
    /// 控件上添加元数据 lang（值为 "key" 或 "模块/key"）后，UIManager 会自动刷新它的文本。
    /// </summary>
    public static class LangManager
    {
        public const string Directory = AssetAssistant.StreamingRoot + "/Languages";
        public const string DefaultLanguage = "English";
        public const string DefaultModule = "Default";
        public const string MetaKey = "lang";
        private const string Suffix = "_Lang.json";

        /// <summary>当前语言（可订阅 OnChanged）</summary>
        public static readonly Ref<string> CurrentLanguage = new();

        /// <summary>语言切换并加载完成后触发</summary>
        public static event Action OnLanguageChanged;

        public static IReadOnlyList<string> Languages { get; private set; } = Array.Empty<string>();
        public static IReadOnlyList<string> Modules { get; private set; } = Array.Empty<string>();

        private static Dictionary<string, Dictionary<string, string>> _texts = new();
        private static readonly HashSet<string> ReportedMissing = new(); // 同一个 key 只警告一次
        private static readonly Dictionary<string, HashSet<string>> Missing = new();
        private static bool _initialized;

        // 系统语言代码 → 语言文件名
        private static readonly Dictionary<string, string> LocaleNames = new()
        {
            ["zh"] = "Chinese", ["en"] = "English", ["ms"] = "Malayu", ["ja"] = "Japanese", ["ko"] = "Korean",
            ["fr"] = "French", ["de"] = "German", ["es"] = "Spanish", ["ru"] = "Russian", ["pt"] = "Portuguese",
        };

        /// <summary>扫描语言目录，得到可用的语种和模块</summary>
        public static void Wake()
        {
            if (_initialized) return;
            _initialized = true;
            var languages = new SortedSet<string>(StringComparer.Ordinal);
            var modules = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string file in ResourceLoader.ListDirectory(Directory))
            {
                if (!TryParseFileName(file, out string language, out string module)) continue;
                languages.Add(language);
                modules.Add(module);
            }
            Languages = languages.ToList();
            Modules = modules.ToList();
        }

        public static bool TryParseFileName(string file, out string language, out string module)
        {
            language = module = null;
            if (!file.EndsWith(Suffix, StringComparison.Ordinal)) return false;
            string[] parts = file[..^Suffix.Length].Split('_', 2);
            if (parts.Length != 2) return false;
            (language, module) = (parts[0], parts[1]);
            return true;
        }

        /// <summary>与系统语言对应的可用语言，没有时返回 English</summary>
        public static string SystemLanguage
        {
            get
            {
                Wake();
                return LocaleNames.TryGetValue(OS.GetLocaleLanguage(), out string name) && Languages.Contains(name) ? name : DefaultLanguage;
            }
        }

        /// <summary>切换语言；为空时跟随系统。全部模块读完后才整体替换，不会出现一半新一半旧。</summary>
        public static Task SetLanguage(string language = null)
        {
            Wake();
            if (string.IsNullOrWhiteSpace(language)) language = SystemLanguage;
            if (!Languages.Contains(language))
            {
                HowLog.Warning($"LangManager: 没有语言 {language}，改用 {DefaultLanguage}");
                language = DefaultLanguage;
            }

            var texts = new Dictionary<string, Dictionary<string, string>>();
            foreach (string module in Modules)
            {
                string file = $"Languages/{language}_{module}{Suffix}";
                texts[module] = new Dictionary<string, string>();
                string json = AssetAssistant.ImportText(file);
                if (string.IsNullOrEmpty(json)) continue;
                try
                {
                    texts[module] = DataAssistant.FromJson<Dictionary<string, string>>(json) ?? texts[module];
                }
                catch (Exception e)
                {
                    HowLog.Error($"语言文件解析错误: {file}\n{e.Message}");
                }
            }

            _texts = texts;
            ReportedMissing.Clear();
            CurrentLanguage.Value = language;
            HowRoot.InvokeSafe(OnLanguageChanged, "LangManager.OnLanguageChanged");
            return Task.CompletedTask;
        }

        public static Task SetLanguage(EnumKeyBase language) => SetLanguage(language?.name);

        /// <summary>取文本；缺失时返回 key 本身并警告一次</summary>
        public static string GetLangContent(string module, string key)
        {
            if (TryGetLangContent(module, key, out string content)) return content;
            ReportMissing(module, key);
            return key;
        }

        public static string GetLangContent(EnumKeyBase module, string key) => GetLangContent(module?.name, key);
        public static string GetLangContent(string key) => GetLangContent(DefaultModule, key);

        public static bool TryGetLangContent(string module, string key, out string content)
        {
            content = null;
            return module != null && key != null && _texts.TryGetValue(module, out var texts) && texts.TryGetValue(key, out content);
        }

        /// <summary>刷新节点及其子节点中带 lang 元数据的控件</summary>
        public static void Localize(Node root)
        {
            if (root.HasMeta(MetaKey))
            {
                string key = root.GetMeta(MetaKey).AsString();
                int slash = key.IndexOf('/');
                string text = slash < 0 ? GetLangContent("UI", key) : GetLangContent(key[..slash], key[(slash + 1)..]);
                switch (root)
                {
                    case Label label: label.Text = text; break;
                    case Button button: button.Text = text; break;
                    case RichTextLabel rich: rich.Text = text; break;
                    case LineEdit edit: edit.PlaceholderText = text; break;
                    default: HowLog.Warning($"LangManager: {root.GetPath()} 的类型 {root.GetClass()} 不支持 lang 元数据"); break;
                }
            }
            foreach (var child in root.GetChildren()) Localize(child);
        }

        /// <summary>运行期间遇到的缺失 key：模块名 → key 集合</summary>
        public static IReadOnlyDictionary<string, HashSet<string>> MissingKeys => Missing;
        public static int MissingCount => Missing.Values.Sum(set => set.Count);

        public static void ClearMissingKeys()
        {
            Missing.Clear();
            ReportedMissing.Clear();
        }

        private static void ReportMissing(string module, string key)
        {
            if (key == null) return;
            module ??= "";
            if (!Missing.TryGetValue(module, out var set)) Missing[module] = set = new HashSet<string>();
            set.Add(key);
            if (ReportedMissing.Add(module + "/" + key))
                HowLog.Warning($"[LangManager] 缺少文本: 语言={CurrentLanguage.Value ?? "未加载"} 模块={module} key={key}");
        }
    }
}
