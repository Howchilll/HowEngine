using Godot;

namespace HowFrame
{
    /// <summary>
    /// 带固定更新频率的节点基类（对应 Unity 版的 HowMono）。重写 fps 设置频率，默认 60。
    /// </summary>
    public abstract partial class HowNode : Node
    {
        private UpdateHelper _helper;

        protected virtual int fps => 60;

        public override void _Ready()
        {
            OnStart();
            _helper = new UpdateHelper(fps);
            _helper.OnUpdate += OnUpdate;
        }

        public override void _ExitTree()
        {
            _helper?.Dispose();
            _helper = null;
        }

        protected virtual void OnStart() { }

        /// <summary>按 fps 频率调用</summary>
        protected virtual void OnUpdate() { }
    }
}
