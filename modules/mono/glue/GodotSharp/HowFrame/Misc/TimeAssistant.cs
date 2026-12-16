using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace HowFrame
{
    public static class TimeAssistant
    {
        private static readonly Dictionary<string, double> Timers = new();
        private static Tween _tween;

        private static double Now => Time.GetTicksUsec() / 1_000_000.0;

        /// <summary>距上次达到阈值过了多久、这次是否达到。首次调用视为达到。按真实时间计算。</summary>
        public static (float deltaTime, bool reachedThreshold) TimeCheck(string name, float threshold)
        {
            double now = Now;
            if (!Timers.TryGetValue(name, out double last))
            {
                Timers[name] = now;
                return (0f, true);
            }
            bool reached = now - last >= threshold;
            if (reached) Timers[name] = now;
            return ((float)(now - last), reached);
        }

        public static void ClearAllTimers() => Timers.Clear();
        public static void ClearTimer(string name) => Timers.Remove(name);

        /// <summary>设置游戏速度；duration 大于 0 时按真实时间平滑过渡</summary>
        public static void SetTimeScale(float target, float duration = 0f, Tween.TransitionType ease = Tween.TransitionType.Linear)
        {
            _tween?.Kill();
            _tween = null;
            if (duration <= 0f)
            {
                Engine.TimeScale = target;
                return;
            }
            _tween = HowRoot.Instance.CreateTween().SetIgnoreTimeScale().SetTrans(ease);
            _tween.TweenMethod(Callable.From<double>(v => Engine.TimeScale = v), Engine.TimeScale, (double)target, duration);
        }

        public static void ResetTimeScale(float duration = 0f, Tween.TransitionType ease = Tween.TransitionType.Linear) => SetTimeScale(1f, duration, ease);

        /// <summary>mm:ss.mmm，超过一小时为 HH:mm:ss.mmm</summary>
        public static string TimeToString(float time)
        {
            var span = TimeSpan.FromSeconds(time);
            return span.TotalHours >= 1
                ? $"{(int)span.TotalHours:D2}:{span.Minutes:D2}:{span.Seconds:D2}.{span.Milliseconds:D3}"
                : $"{span.Minutes:D2}:{span.Seconds:D2}.{span.Milliseconds:D3}";
        }

        /// <summary>把 "HH:mm:ss.mmm" 或 "mm:ss.mmm" 转成毫秒</summary>
        public static long StringToTime(string text)
        {
            string[] parts = text.Split(':');
            if (parts.Length is not (2 or 3)) throw new FormatException("时间格式应为 mm:ss.mmm 或 HH:mm:ss.mmm");
            long hours = parts.Length == 3 ? long.Parse(parts[0], CultureInfo.InvariantCulture) : 0;
            long minutes = long.Parse(parts[^2], CultureInfo.InvariantCulture);
            decimal seconds = decimal.Parse(parts[^1], CultureInfo.InvariantCulture);
            return hours * 3_600_000 + minutes * 60_000 + (long)(seconds * 1000);
        }
    }
}
