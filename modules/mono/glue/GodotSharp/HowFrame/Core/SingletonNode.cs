using Godot;

namespace HowFrame
{
    /// <summary>单例节点（对应 Unity 版的 SingletonMono）。重复创建的实例会自动释放。</summary>
    public abstract partial class SingletonNode<T> : Node where T : Node
    {
        public static T Instance { get; private set; }

        protected virtual void Init() { }

        public override void _EnterTree()
        {
            if (Instance != null && IsInstanceValid(Instance) && Instance != this)
            {
                QueueFree();
                return;
            }
            Instance = this as T;
            Init();
        }

        public override void _ExitTree()
        {
            if (Instance == this) Instance = null;
        }
    }
}
