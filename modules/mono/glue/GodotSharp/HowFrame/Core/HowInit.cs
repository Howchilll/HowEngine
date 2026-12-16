using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace HowFrame
{
    /// <summary>
    /// 框架总初始化：先加载 Instance 标签下的框架资源，再依次 Wake 各助手。
    /// - 多次调用 Init() 共享同一个初始化任务；
    /// - 单个模块 Wake 抛异常只记录错误，不会中断其余模块；
    /// - 业务侧用 IsReady / WhenReady / Ready 等待框架就绪。
    /// </summary>
    public static class HowInit
    {
        /// <summary>框架自身资源所在的标签（可选目录）</summary>
        public const string InstanceLabel = "Instance";

        private static readonly List<string> FailedNames = new();
        private static Task _initTask;

        public static bool IsReady { get; private set; }
        public static bool IsStarted => _initTask != null;
        public static int FailedModules => FailedNames.Count;
        public static IReadOnlyList<string> FailedModuleNames => FailedNames;

        /// <summary>初始化完成时触发一次。已就绪后再订阅请用 WhenReady。</summary>
        public static event Action OnReady;

        /// <summary>可 await 的初始化任务；尚未开始时会启动它</summary>
        public static Task Ready => Init();

        public static Task Init() => _initTask ??= InitCore();

        public static void WhenReady(Action action)
        {
            if (action == null) return;
            if (IsReady) action();
            else OnReady += action;
        }

        private static async Task InitCore()
        {
            await HowRoot.WaitInsideTree();
            if (AssetAssistant.HasLabel(InstanceLabel)) await AssetAssistant.LoadLabelsAsync(InstanceLabel);

            FailedNames.Clear();
            // 基础设施优先，UI 等依赖资源的模块放后面
            WakeSafe(nameof(TypeAssistant), TypeAssistant.Wake);
            WakeSafe(nameof(MonoAssistant), MonoAssistant.Wake);
            WakeSafe(nameof(LangManager), LangManager.Wake);
            WakeSafe(nameof(ShaderManager), ShaderManager.Wake);
            WakeSafe(nameof(AudioManager), AudioManager.Wake);
            WakeSafe(nameof(InputAssistant), InputAssistant.Wake);
            WakeSafe(nameof(UIManager), UIManager.Wake);
            WakeSafe(nameof(HowConsole), HowConsole.Wake);

            IsReady = true;
            if (FailedModules > 0) HowLog.Warning($"框架初始化完成，但有 {FailedModules} 个模块失败: {string.Join(", ", FailedNames)}");
            else HowLog.Print("HowFrame 初始化完成");

            var callbacks = OnReady;
            OnReady = null;
            HowRoot.InvokeSafe(callbacks, "HowInit.OnReady");
        }

        private static void WakeSafe(string moduleName, Action wake)
        {
            try
            {
                wake();
            }
            catch (Exception e)
            {
                FailedNames.Add(moduleName);
                HowLog.Error($"[HowInit] {moduleName}.Wake 失败: {e}");
            }
        }
    }
}
