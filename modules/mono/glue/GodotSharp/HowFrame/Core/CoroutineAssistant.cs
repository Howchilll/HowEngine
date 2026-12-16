using System;
using System.Collections;
using System.Collections.Generic;
using Godot;
using HowEnum;

namespace HowFrame
{
    /// <summary>按名字管理的全局定时 / 循环任务，同名任务会先停掉旧的。</summary>
    public static class CoroutineAssistant
    {
        private static readonly Dictionary<string, Coroutine> Coroutines = new();

        /// <summary>无限循环：立即执行一次，之后每隔 interval 秒执行</summary>
        public static void StartLoop(string name, float interval, Action onTick, Action onStart = null)
            => Run(name, CoroutineHelper.RunLoop(interval, onTick, onStart));

        /// <summary>有限循环：执行 loopCount 次后调用 onComplete</summary>
        public static void StartLoop(string name, int loopCount, float interval, Action onLoop, Action onStart = null, Action onComplete = null)
            => Run(name, CoroutineHelper.RunCount(loopCount, interval, onLoop, onStart, onComplete));

        public static void DelayInvoke(string name, float delay, Action onComplete)
            => Run(name, CoroutineHelper.RunDelay(delay, onComplete));

        public static void DelayInvoke(float delay, Action onComplete)
            => HowRoot.Instance.StartCoroutine(CoroutineHelper.RunDelay(delay, onComplete));

        public static void Stop(string name)
        {
            if (Coroutines.Remove(name, out var coroutine)) HowRoot.Instance.StopCoroutine(coroutine);
        }

        public static void StartLoop(EnumKeyBase key, float interval, Action onTick, Action onStart = null)
            => StartLoop(key.name, interval, onTick, onStart);

        public static void StartLoop(EnumKeyBase key, int loopCount, float interval, Action onLoop, Action onStart = null, Action onComplete = null)
            => StartLoop(key.name, loopCount, interval, onLoop, onStart, onComplete);

        public static void DelayInvoke(EnumKeyBase key, float delay, Action onComplete) => DelayInvoke(key.name, delay, onComplete);
        public static void Stop(EnumKeyBase key) => Stop(key.name);

        private static void Run(string name, IEnumerator routine)
        {
            Stop(name);
            var coroutine = HowRoot.Instance.StartCoroutine(routine);
            if (!coroutine.Finished) Coroutines[name] = coroutine;
        }

        internal static void Wake() { }
    }

    /// <summary>挂在某个节点上的单个定时任务，节点释放后自动停止。</summary>
    public class CoroutineHelper(Node runner)
    {
        private Coroutine _coroutine;

        public bool IsRunning => _coroutine is { Finished: false };

        public void StartLoop(float interval, Action onTick, Action onStart = null) => Run(RunLoop(interval, onTick, onStart));

        public void StartLoop(int loopCount, float interval, Action onLoop, Action onStart = null, Action onComplete = null)
            => Run(RunCount(loopCount, interval, onLoop, onStart, onComplete));

        public void DelayInvoke(float delay, Action onComplete) => Run(RunDelay(delay, onComplete));

        public void Stop()
        {
            runner.StopCoroutine(_coroutine);
            _coroutine = null;
        }

        private void Run(IEnumerator routine)
        {
            Stop();
            _coroutine = runner.StartCoroutine(routine);
        }

        internal static IEnumerator RunLoop(float interval, Action onTick, Action onStart)
        {
            onStart?.Invoke();
            while (true)
            {
                onTick?.Invoke();
                yield return new WaitForSeconds(interval);
            }
        }

        internal static IEnumerator RunCount(int loopCount, float interval, Action onLoop, Action onStart, Action onComplete)
        {
            onStart?.Invoke();
            for (int i = 0; i < loopCount; i++)
            {
                onLoop?.Invoke();
                yield return new WaitForSeconds(interval);
            }
            onComplete?.Invoke();
        }

        internal static IEnumerator RunDelay(float delay, Action onComplete)
        {
            yield return new WaitForSeconds(delay);
            onComplete?.Invoke();
        }
    }
}
