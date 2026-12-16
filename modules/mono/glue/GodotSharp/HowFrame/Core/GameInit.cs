using System;
using System.Threading.Tasks;
using Godot;

namespace HowFrame
{
    /// <summary>
    /// 启动场景入口：初始化框架 → 加载默认语言 → 预加载业务资源。
    /// 在游戏工程里写一个子类挂到启动场景的根节点即可：public partial class Boot : GameInit
    /// </summary>
    public abstract partial class GameInit : Node
    {
        /// <summary>默认语言（语言文件名里的名字），留空则跟随系统语言，找不到时用 English</summary>
        [Export] public string DefaultLanguage = "";

        /// <summary>初始化时预加载的标签（资源根目录下的子文件夹名）</summary>
        [Export] public string[] PreloadLabels = { "UI", "Audio", "Prefab" };

        private static Task _initTask;

        /// <summary>业务资源预加载进度 0~1</summary>
        public static float Progress { get; private set; }

        public static bool IsReady { get; private set; }

        /// <summary>初始化完成时触发一次。已就绪后再订阅请用 WhenReady。</summary>
        public static event Action OnReady;

        /// <summary>可 await 的初始化任务（场景中没有 GameInit 时为 null）</summary>
        public static Task InitTask => _initTask;

        public static void WhenReady(Action action)
        {
            if (action == null) return;
            if (IsReady) action();
            else OnReady += action;
        }

        public override async void _Ready()
        {
            try
            {
                // 场景重载时复用同一个初始化任务
                await (_initTask ??= Starter());
                if (IsInstanceValid(this)) OnGameReady();
            }
            catch (Exception e)
            {
                HowLog.Error($"GameInit 初始化异常: {e}");
            }
        }

        /// <summary>框架初始化后、加载语言和业务资源前调用，可在这里读取存档、返回语言名</summary>
        protected virtual string OnFrameReady() => DefaultLanguage;

        /// <summary>全部就绪后调用，在这里打开第一个界面</summary>
        protected abstract void OnGameReady();

        private async Task Starter()
        {
            await HowInit.Init();
            await LangManager.SetLanguage(OnFrameReady());

            Progress = 0f;
            await AssetAssistant.LoadLabelsAsync(null, p => Progress = p, PreloadLabels);
            IsReady = true;

            var callbacks = OnReady;
            OnReady = null;
            HowRoot.InvokeSafe(callbacks, "GameInit.OnReady");
        }
    }
}
