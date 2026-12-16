using System.Collections.Generic;
using System.Linq;
using Godot;
using HowEnum;
using static HowFrame.AssetAssistant;

namespace HowFrame
{
    public static class UIManager
    {
        private static Node _uiRoot;
        private static readonly Dictionary<short, CanvasLayer> Canvases = new();
        private static readonly Dictionary<string, PanelBase> UIObjects = new Dictionary<string, PanelBase>();

        #region Show UI

        /// <summary>层级越大越晚渲染。同名面板复用并移动到指定层。</summary>
        public static void Show(string UIName, short uiLevel = 0)
        {
            ShowInternal(false, uiLevel, new[] { UIName });
        }

        public static void Show(params string[] UINames)
        {
            ShowInternal(false, 0, UINames);
        }

        public static void Show(short uiLevel, params string[] UINames)
        {
            ShowInternal(false, uiLevel, UINames);
        }

        public static void Show(bool father = false, params string[] UINames)
        {
            ShowInternal(father, 0, UINames);
        }

        /// <summary>father 为 true 时，第一个名称表示已加载的父面板，其余面板挂到它下面。</summary>
        public static void Show(bool father, short uiLevel, params string[] UINames)
        {
            ShowInternal(father, uiLevel, UINames);
        }

        public static void Show(string UIName, object parameter, short uiLevel = 0)
        {
            Show(UIName, uiLevel);
            if (TryGetPanel(UIName, out var panel))
                panel.WhenShowWithParameter(parameter);
        }

        public static void Show(EnumKeyBase UIName, short uiLevel = 0)
        {
            Show(UIName.name, uiLevel);
        }

        public static void Show(EnumKeyBase UIName, object parameter, short uiLevel = 0)
        {
            Show(UIName.name, parameter, uiLevel);
        }

        public static void Show(bool father = false, params EnumKeyBase[] UINames)
        {
            ShowInternal(father, 0, UINames.Select(k => k.name).ToArray());
        }

        public static void Show(bool father, short uiLevel, params EnumKeyBase[] UINames)
        {
            ShowInternal(father, uiLevel, UINames.Select(k => k.name).ToArray());
        }

        public static void Show(params EnumKeyBase[] UINames)
        {
            ShowInternal(false, 0, UINames.Select(k => k.name).ToArray());
        }

        public static void Show(short uiLevel, params EnumKeyBase[] UINames)
        {
            ShowInternal(false, uiLevel, UINames.Select(k => k.name).ToArray());
        }

        private static void ShowInternal(bool father, short uiLevel, string[] names)
        {
            if (names == null || names.Length == 0) return;
            Wake();

            var canvas = GetOrCreateCanvas(uiLevel);
            Node parent = canvas;
            int firstPanel = 0;
            if (father && TryGetPanel(names[0], out var fatherPanel))
            {
                // 移动整个父面板树，让嵌套面板保持在同一个层级
                Node rootPanel = fatherPanel;
                while (rootPanel.GetParent() is { } up and not CanvasLayer) rootPanel = up;
                if (rootPanel.GetParent() != canvas) Move(rootPanel, canvas);
                parent = fatherPanel;
                firstPanel = 1;
            }

            for (int i = firstPanel; i < names.Length; i++)
            {
                string name = names[i];
                if (string.IsNullOrEmpty(name)) continue;

                if (!TryGetPanel(name, out var panel))
                {
                    var scene = AddressableGet<PackedScene>(name);
                    if (scene == null)
                    {
                        HowLog.Error($"UIManager: 面板场景 {name} 加载失败，请确认它在已加载的标签目录里");
                        continue;
                    }

                    var instance = scene.Instantiate();
                    panel = instance as PanelBase;
                    if (panel == null)
                    {
                        HowLog.Error($"UIManager: 面板场景 {name} 的根节点没有挂继承 PanelBase 的脚本");
                        instance.QueueFree();
                        continue;
                    }

                    parent.AddChild(panel);
                    UIObjects[name] = panel;
                    panel.BindView();
                    panel.Init();
                    NotifyLanguageChanged(panel);
                }
                else if (panel.GetParent() != parent)
                {
                    if (panel == parent || panel.IsAncestorOf(parent))
                    {
                        HowLog.Error($"UIManager: 无法将 {name} 挂到它自己的子节点下");
                        continue;
                    }
                    Move(panel, parent);
                }

                // 重新显示的面板排到同层最前
                panel.GetParent().MoveChild(panel, -1);
                panel.Show();
                panel.WhenShow();
                panel.FocusDefault();
            }
        }

        private static void Move(Node node, Node parent)
        {
            node.GetParent()?.RemoveChild(node);
            parent.AddChild(node);
        }

        private static bool TryGetPanel(string name, out PanelBase panel)
        {
            if (UIObjects.TryGetValue(name, out panel) && GodotObject.IsInstanceValid(panel)) return true;
            panel = null;
            return false;
        }

        #endregion

        #region Hide UI

        public static void Hide(bool destroy = false, params string[] UINames)
        {
            HidePanels(UINames.Where(name => UIObjects.ContainsKey(name))
                .Select(name => UIObjects[name]).ToArray(), destroy);
        }

        public static void Hide(params string[] UINames)
        {
            Hide(false, UINames);
        }

        public static void Hide(bool destroy = false, params EnumKeyBase[] UINames)
        {
            Hide(destroy, UINames.Select(k => k.name).ToArray());
        }

        public static void Hide(params EnumKeyBase[] UINames)
        {
            Hide(false, UINames.Select(k => k.name).ToArray());
        }

        /// <summary>关闭指定层下的所有面板，包含嵌套面板；保留该层供后续复用。</summary>
        public static void HideLevel(short uiLevel, bool destroy = false)
        {
            if (!Canvases.TryGetValue(uiLevel, out var canvas) || !GodotObject.IsInstanceValid(canvas)) return;
            HidePanels(UIObjects.Values.Where(panel => GodotObject.IsInstanceValid(panel) &&
                canvas.IsAncestorOf(panel)).ToArray(), destroy);
        }

        /// <summary>关闭所有面板，同时清空导航栈。</summary>
        public static void HideAll(bool destroy = false)
        {
            NavStack.Clear();
            HidePanels(UIObjects.Values.ToArray(), destroy);
        }

        public static void Hide(PanelBase panel, bool destroy = false)
        {
            if (panel == null) return;
            if (!UIObjects.ContainsValue(panel))
            {
                HowLog.Warning($"UIManager: 未在管理列表中找到该面板引用 {panel.GetType().Name}");
                return;
            }
            HidePanels(new[] { panel }, destroy);
        }

        private static void HidePanels(PanelBase[] panels, bool destroy)
        {
            var targets = new HashSet<PanelBase>(panels.Where(GodotObject.IsInstanceValid));
            if (destroy)
            {
                // 父面板销毁时，同时清理跟随销毁的子面板缓存。
                foreach (var panel in UIObjects.Values.ToArray())
                {
                    if (GodotObject.IsInstanceValid(panel) && panels.Any(parent =>
                        GodotObject.IsInstanceValid(parent) && parent.IsAncestorOf(panel)))
                        targets.Add(panel);
                }
            }

            // 回调可能修改管理列表，因此始终遍历快照。
            foreach (var panel in targets)
            {
                if (GodotObject.IsInstanceValid(panel) && panel.Visible)
                    panel.WhenHide();
            }

            foreach (var panel in targets)
            {
                if (!GodotObject.IsInstanceValid(panel)) continue;
                if (destroy)
                {
                    foreach (var key in UIObjects.Where(pair => pair.Value == panel).Select(pair => pair.Key).ToArray())
                    {
                        UIObjects.Remove(key);
                        NavStack.RemoveAll(entry => entry.Name == key); // 已销毁的面板不能再被 Back 回来
                    }
                    panel.QueueFree();
                }
                else
                {
                    panel.Hide();
                }
            }
        }

        #endregion

        #region Navigation Stack

        private readonly struct NavEntry
        {
            public readonly string Name;
            public readonly short Level;

            public NavEntry(string name, short level)
            {
                Name = name;
                Level = level;
            }
        }

        // 导航栈：Push 打开的面板按顺序入栈，Back 关闭栈顶并重新显示上一个。
        // 与 Show/Hide 互不干扰：直接 Show 的面板不入栈。
        private static readonly List<NavEntry> NavStack = new List<NavEntry>();

        /// <summary>导航栈深度</summary>
        public static int StackCount => NavStack.Count;

        /// <summary>导航栈顶的面板名，栈空时为 null</summary>
        public static string StackTop => NavStack.Count > 0 ? NavStack[NavStack.Count - 1].Name : null;

        /// <summary>
        /// 打开面板并压入导航栈。hidePrevious 为 true 时隐藏当前栈顶（Back 时会重新显示）。
        /// 面板已在栈中时会被移到栈顶。
        /// </summary>
        public static void Push(string UIName, object parameter = null, short uiLevel = 0, bool hidePrevious = true)
        {
            if (string.IsNullOrEmpty(UIName)) return;

            if (hidePrevious && NavStack.Count > 0 && StackTop != UIName)
                Hide(false, StackTop);

            NavStack.RemoveAll(entry => entry.Name == UIName);
            NavStack.Add(new NavEntry(UIName, uiLevel));

            if (parameter != null) Show(UIName, parameter, uiLevel);
            else Show(UIName, uiLevel);
        }

        public static void Push(EnumKeyBase UIName, object parameter = null, short uiLevel = 0, bool hidePrevious = true)
        {
            Push(UIName.name, parameter, uiLevel, hidePrevious);
        }

        /// <summary>
        /// 关闭栈顶面板并重新显示上一个。栈为空时返回 false（可据此决定是否弹出"退出游戏"等）。
        /// </summary>
        public static bool Back(bool destroy = false)
        {
            if (NavStack.Count == 0) return false;

            var top = NavStack[NavStack.Count - 1];
            NavStack.RemoveAt(NavStack.Count - 1);
            Hide(destroy, top.Name);

            if (NavStack.Count > 0)
            {
                var previous = NavStack[NavStack.Count - 1];
                if (!Check(previous.Name))
                    ShowInternal(false, previous.Level, new[] { previous.Name });
            }
            return true;
        }

        /// <summary>连续 Back 直到指定面板位于栈顶；栈中没有该面板时不做任何事并返回 false。</summary>
        public static bool BackTo(string UIName, bool destroy = false)
        {
            if (NavStack.All(entry => entry.Name != UIName)) return false;
            while (StackTop != UIName && Back(destroy)) { }
            return true;
        }

        public static bool BackTo(EnumKeyBase UIName, bool destroy = false)
        {
            return BackTo(UIName.name, destroy);
        }

        /// <summary>清空导航栈（不关闭面板）</summary>
        public static void ClearStack()
        {
            NavStack.Clear();
        }

        #endregion

        #region Language

        private static void RefreshLanguage()
        {
            foreach (var panel in UIObjects.Values.ToArray())
                NotifyLanguageChanged(panel);
        }

        private static void NotifyLanguageChanged(PanelBase panel)
        {
            if (!GodotObject.IsInstanceValid(panel) || LangManager.CurrentLanguage.Value == null) return;
            try
            {
                LangManager.Localize(panel);
                panel.WhenLanguageChanged();
            }
            catch (System.Exception e)
            {
                HowLog.Error($"UIManager: {panel.GetType().Name}.WhenLanguageChanged 异常: {e}");
            }
        }

        #endregion

        #region Check UI

        public static bool Check(string UIName)
        {
            return TryGetPanel(UIName, out var panel) && panel.IsVisibleInTree();
        }

        public static bool Check(EnumKeyBase UIName)
        {
            return Check(UIName.name);
        }

        /// <summary>已创建的面板（名字、实例、是否显示），调试用</summary>
        public static IEnumerable<(string name, PanelBase panel, bool visible)> Panels()
        {
            foreach (var pair in UIObjects)
                yield return (pair.Key, pair.Value, GodotObject.IsInstanceValid(pair.Value) && pair.Value.IsVisibleInTree());
        }

        /// <summary>导航栈（栈底 → 栈顶）的面板名，调试用</summary>
        public static IReadOnlyList<string> StackNames => NavStack.Select(entry => entry.Name).ToList();

        #endregion

        /// <summary>取已创建的面板实例；未创建时返回 null</summary>
        public static T Get<T>(string UIName) where T : PanelBase => TryGetPanel(UIName, out var panel) ? panel as T : null;

        /// <summary>创建常驻的 UIRoot；各层 CanvasLayer 在 Show 时创建。</summary>
        public static void Wake()
        {
            if (GodotObject.IsInstanceValid(_uiRoot)) return;

            Canvases.Clear();
            UIObjects.Clear();
            NavStack.Clear();
            LangManager.OnLanguageChanged -= RefreshLanguage; // 重复 Wake 时避免重复订阅
            LangManager.OnLanguageChanged += RefreshLanguage;
            _uiRoot = new Node { Name = "UIRoot" };
            HowRoot.Instance.AddChild(_uiRoot);
        }

        private static CanvasLayer GetOrCreateCanvas(short uiLevel)
        {
            if (Canvases.TryGetValue(uiLevel, out var canvas) && GodotObject.IsInstanceValid(canvas)) return canvas;
            canvas = new CanvasLayer { Name = $"Canvas_{uiLevel}", Layer = uiLevel };
            _uiRoot.AddChild(canvas);
            Canvases[uiLevel] = canvas;
            return canvas;
        }
    }
}
