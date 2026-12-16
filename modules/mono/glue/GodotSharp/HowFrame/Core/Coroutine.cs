using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace HowFrame
{
    /// <summary>协程里的等待指令；返回 true 时继续往下执行</summary>
    public abstract class YieldInstruction
    {
        /// <param name="delta">受 TimeScale 影响的帧间隔</param>
        /// <param name="unscaledDelta">真实帧间隔</param>
        internal abstract bool IsDone(double delta, double unscaledDelta);
    }

    /// <summary>等待若干秒（受 TimeScale 影响）</summary>
    public sealed class WaitForSeconds(double seconds) : YieldInstruction
    {
        private double _left = seconds;
        internal override bool IsDone(double delta, double unscaledDelta) => (_left -= delta) <= 0;
    }

    /// <summary>等待若干秒（真实时间，不受 TimeScale 影响）</summary>
    public sealed class WaitForSecondsRealtime(double seconds) : YieldInstruction
    {
        private double _left = seconds;
        internal override bool IsDone(double delta, double unscaledDelta) => (_left -= unscaledDelta) <= 0;
    }

    public sealed class WaitUntil(Func<bool> predicate) : YieldInstruction
    {
        internal override bool IsDone(double delta, double unscaledDelta) => predicate();
    }

    public sealed class WaitWhile(Func<bool> predicate) : YieldInstruction
    {
        internal override bool IsDone(double delta, double unscaledDelta) => !predicate();
    }

    public sealed class Coroutine : YieldInstruction
    {
        internal readonly Node Owner;
        internal readonly Stack<IEnumerator> Stack = new();

        /// <summary>是否已结束（正常结束、被停止或所属节点已释放）</summary>
        public bool Finished { get; internal set; }

        internal Coroutine(Node owner, IEnumerator routine)
        {
            Owner = owner;
            Stack.Push(routine);
        }

        internal override bool IsDone(double delta, double unscaledDelta) => Finished;
    }

    /// <summary>
    /// Unity 风格的协程。可以 yield return：
    /// null（等一帧）、WaitForSeconds、WaitForSecondsRealtime、WaitUntil、WaitWhile、另一个 Coroutine、嵌套的 IEnumerator、Task。
    /// 节点释放后协程自动停止；节点因暂停而不处理时，协程一起暂停。
    /// </summary>
    public static class CoroutineRunner
    {
        private static readonly List<Coroutine> Running = new();
        private static ulong _lastTicks;

        public static Coroutine StartCoroutine(this Node owner, IEnumerator routine)
        {
            ArgumentNullException.ThrowIfNull(owner);
            ArgumentNullException.ThrowIfNull(routine);
            _ = HowRoot.Instance; // 确保驱动节点存在
            var coroutine = new Coroutine(owner, routine);
            Step(coroutine, 0, 0);
            if (!coroutine.Finished) Running.Add(coroutine);
            return coroutine;
        }

        public static void StopCoroutine(this Node owner, Coroutine coroutine)
        {
            if (coroutine != null) coroutine.Finished = true;
        }

        public static void StopAllCoroutines(this Node owner)
        {
            foreach (var coroutine in Running)
                if (coroutine.Owner == owner) coroutine.Finished = true;
        }

        internal static void Tick(double delta)
        {
            ulong now = Time.GetTicksUsec();
            double unscaled = _lastTicks == 0 ? delta : (now - _lastTicks) / 1_000_000.0;
            _lastTicks = now;

            int count = Running.Count; // 本帧新启动的协程从下一帧开始计时
            for (int i = 0; i < count; i++)
            {
                var coroutine = Running[i];
                if (coroutine.Finished) continue;
                if (!GodotObject.IsInstanceValid(coroutine.Owner)) coroutine.Finished = true;
                else if (!coroutine.Owner.IsInsideTree() || coroutine.Owner.CanProcess()) Step(coroutine, delta, unscaled);
            }
            Running.RemoveAll(c => c.Finished);
        }

        private static void Step(Coroutine coroutine, double delta, double unscaled)
        {
            try
            {
                while (!coroutine.Finished && coroutine.Stack.Count > 0)
                {
                    var routine = coroutine.Stack.Peek();
                    switch (routine.Current)
                    {
                        case YieldInstruction wait when !wait.IsDone(delta, unscaled):
                            return;
                        case Task task when !task.IsCompleted:
                            return;
                    }

                    if (!routine.MoveNext())
                    {
                        coroutine.Stack.Pop();
                        if (coroutine.Stack.Count == 0) break;
                        // 回到外层：外层的 Current 还是刚结束的嵌套协程，直接继续往下走
                        if (!Advance(coroutine)) return;
                        continue;
                    }

                    if (!Enter(coroutine, routine.Current)) return;
                }
            }
            catch (Exception e)
            {
                HowLog.Error($"[Coroutine] 协程异常，已停止: {e}");
            }
            coroutine.Finished = true;
        }

        private static bool Advance(Coroutine coroutine)
        {
            while (coroutine.Stack.Count > 0)
            {
                var outer = coroutine.Stack.Peek();
                if (outer.MoveNext()) return Enter(coroutine, outer.Current);
                coroutine.Stack.Pop();
            }
            return true;
        }

        /// <summary>处理 yield 出来的值；返回 true 表示立即进入嵌套协程，false 表示等下一帧</summary>
        private static bool Enter(Coroutine coroutine, object current)
        {
            if (current is not IEnumerator nested) return false;
            coroutine.Stack.Push(nested);
            return true;
        }
    }
}
