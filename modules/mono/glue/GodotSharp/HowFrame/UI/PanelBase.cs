using Godot;

namespace HowFrame
{
    /// <summary>
    /// 面板基类，挂在面板场景的根节点上，生命周期由 UIManager 驱动：
    /// BindView / Init（首次创建）→ WhenLanguageChanged（首次创建及每次切换语言）→ WhenShow / WhenHide。
    /// </summary>
    public abstract partial class PanelBase : Control
    {
        /// <summary>获取节点并连接信号，由编辑器工具生成的 *.View.cs 重写</summary>
        protected internal virtual void BindView() { }

        protected internal abstract void Init();

        protected internal virtual void WhenShow() { }
        protected internal virtual void WhenHide() { }
        protected internal virtual void WhenShowWithParameter(object parameter) { }

        /// <summary>语言切换后调用。设置了 lang 元数据的控件已自动刷新，这里只处理需要拼接的文本。</summary>
        protected internal virtual void WhenLanguageChanged() { }

        /// <summary>用手柄或键盘操作时，面板打开后默认获得焦点的控件</summary>
        protected virtual Control DefaultFocus => null;

        internal void FocusDefault() => DefaultFocus?.GrabFocus();

        /// <summary>取当前语言的文本；面板文本默认放在 UI 模块</summary>
        protected static string L(string key) => LangManager.GetLangContent("UI", key);

        protected static string L(string key, params object[] args) => string.Format(L(key), args);
    }
}
