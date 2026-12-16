using System;

namespace HowFrame
{
    /// <summary>让普通类也能拿到每帧回调：Update(_Process) / FixedUpdate(_PhysicsProcess) / LateUpdate(本帧最后)。</summary>
    public static class MonoAssistant
    {
        // 先减后加，避免重复添加
        public static void AddUpdate(Action callback)
        {
            if (callback == null) return;
            HowRoot.Instance.Updated -= callback;
            HowRoot.Instance.Updated += callback;
        }

        public static void RemoveUpdate(Action callback) => HowRoot.Instance.Updated -= callback;

        public static void AddFixedUpdate(Action callback)
        {
            if (callback == null) return;
            HowRoot.Instance.FixedUpdated -= callback;
            HowRoot.Instance.FixedUpdated += callback;
        }

        public static void RemoveFixedUpdate(Action callback) => HowRoot.Instance.FixedUpdated -= callback;

        public static void AddLateUpdate(Action callback)
        {
            if (callback == null) return;
            HowRoot.Instance.LateUpdated -= callback;
            HowRoot.Instance.LateUpdated += callback;
        }

        public static void RemoveLateUpdate(Action callback) => HowRoot.Instance.LateUpdated -= callback;

        internal static void Wake() => _ = HowRoot.Instance;
    }
}
