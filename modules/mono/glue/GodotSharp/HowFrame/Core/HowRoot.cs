using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using Godot;

namespace HowFrame
{
    /// <summary>
    /// 框架的常驻根节点，切换场景时不会销毁：驱动协程与每帧回调，并负责把后台线程的任务派发回主线程。
    /// 首次访问 Instance 时自动创建，请在主线程访问。
    /// </summary>
    public partial class HowRoot : Node
    {
        private static HowRoot _instance;
        private static readonly ConcurrentQueue<Action> MainThreadQueue = new();

        internal event Action Updated;
        internal event Action FixedUpdated;
        internal event Action LateUpdated;

        public static HowRoot Instance
        {
            get
            {
                if (_instance != null && IsInstanceValid(_instance)) return _instance;
                _instance = new HowRoot { Name = "HowRoot", ProcessMode = ProcessModeEnum.Always, ProcessPriority = -1000 };
                _instance.AddChild(new LateNode { Name = "Late", ProcessPriority = int.MaxValue });
                // 场景初始化期间不能直接改根节点的子节点，统一延迟到本帧末尾
                Tree.Root.CallDeferred(Node.MethodName.AddChild, _instance);
                return _instance;
            }
        }

        public static SceneTree Tree => (SceneTree)Engine.GetMainLoop();

        /// <summary>当前帧间隔（受 Engine.TimeScale 影响）</summary>
        public static float DeltaTime => (float)Tree.Root.GetProcessDeltaTime();

        /// <summary>等待下一帧</summary>
        public static SignalAwaiter NextFrame() => Tree.ToSignal(Tree, SceneTree.SignalName.ProcessFrame);

        /// <summary>等待根节点真正进入场景树</summary>
        internal static async Task WaitInsideTree()
        {
            while (!Instance.IsInsideTree()) await NextFrame();
        }

        /// <summary>在主线程的下一帧执行，可从任意线程调用</summary>
        public static void RunOnMainThread(Action action)
        {
            if (action != null) MainThreadQueue.Enqueue(action);
        }

        /// <summary>依次执行委托里的每个回调，单个回调抛异常不影响其余</summary>
        internal static void InvokeSafe(Action action, string source)
        {
            if (action == null) return;
            foreach (Action callback in action.GetInvocationList())
            {
                try { callback(); }
                catch (Exception e) { HowLog.Error($"[{source}] 回调异常: {e}"); }
            }
        }

        public override void _Process(double delta)
        {
            for (int n = MainThreadQueue.Count; n > 0 && MainThreadQueue.TryDequeue(out var action); n--)
            {
                try { action(); }
                catch (Exception e) { HowLog.Exception(e); }
            }

            InvokeSafe(Updated, "Update");
            CoroutineRunner.Tick(delta);
        }

        public override void _PhysicsProcess(double delta) => InvokeSafe(FixedUpdated, "FixedUpdate");

        public override void _ExitTree()
        {
            HowLogCapture.Uninstall();
            AssetAssistant.ReleaseAll();
            ShaderManager.ReleaseAllMaterials();
            if (_instance == this) _instance = null;
        }

        private partial class LateNode : Node
        {
            public override void _Process(double delta) => InvokeSafe(Instance.LateUpdated, "LateUpdate");
        }
    }
}
