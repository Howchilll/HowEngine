using System;
using System.Threading.Tasks;
using Godot;

namespace HowFrame
{
    /// <summary>异步切换场景：后台加载，期间读 LoadValue 显示进度；AllowChange 为 false 时加载完先等着。</summary>
    public static class SceneLoadAssistant
    {
        /// <summary>加载进度 0~1</summary>
        public static float LoadValue { get; private set; }

        /// <summary>加载完成后是否允许切换</summary>
        public static bool AllowChange { get; set; } = true;

        public static bool IsLoading { get; private set; }

        public static event Action<string> OnSceneChanged;

        public static async Task LoadScene(string path, bool allowChange = true)
        {
            if (IsLoading)
            {
                HowLog.Warning($"SceneLoadAssistant: 正在加载其他场景，忽略 {path}");
                return;
            }

            IsLoading = true;
            AllowChange = allowChange;
            LoadValue = 0f;
            try
            {
                var error = ResourceLoader.LoadThreadedRequest(path);
                if (error != Error.Ok)
                {
                    HowLog.Error($"SceneLoadAssistant: 加载失败 {path}（{error}）");
                    return;
                }

                var progress = new Godot.Collections.Array();
                ResourceLoader.ThreadLoadStatus status;
                while ((status = ResourceLoader.LoadThreadedGetStatus(path, progress)) == ResourceLoader.ThreadLoadStatus.InProgress)
                {
                    if (progress.Count > 0) LoadValue = progress[0].AsSingle();
                    await HowRoot.NextFrame();
                }
                if (status != ResourceLoader.ThreadLoadStatus.Loaded)
                {
                    HowLog.Error($"SceneLoadAssistant: 加载失败 {path}（{status}）");
                    return;
                }

                LoadValue = 1f;
                while (!AllowChange) await HowRoot.NextFrame();
                HowRoot.Tree.ChangeSceneToPacked((PackedScene)ResourceLoader.LoadThreadedGet(path));
                do await HowRoot.NextFrame(); while (HowRoot.Tree.CurrentScene == null);
                OnSceneChanged?.Invoke(path);
            }
            finally
            {
                IsLoading = false;
            }
        }
    }
}
