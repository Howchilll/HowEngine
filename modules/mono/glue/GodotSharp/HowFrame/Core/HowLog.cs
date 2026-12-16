using System;
using System.Collections.Concurrent;
using Godot;

namespace HowFrame
{
    /// <summary>框架日志出口，线程安全。</summary>
    public static class HowLog
    {
        /// <summary>编辑器运行或调试版导出时为 true</summary>
        public static readonly bool IsDebug = OS.IsDebugBuild();

        public static void Print(string message) => GD.Print(message);
        public static void Warning(string message) => GD.PushWarning(message);
        public static void Error(string message) => GD.PushError(message);
        public static void Exception(Exception e) => GD.PushError(e.ToString());

        /// <summary>只在调试版输出的警告</summary>
        public static void DebugWarning(string message)
        {
            if (IsDebug) GD.PushWarning(message);
        }
    }

    /// <summary>把引擎日志转发到 HowConsole。日志可能来自任意线程，先入队，再由主线程取出。</summary>
    internal partial class HowLogCapture : Logger
    {
        private const int MaxPending = 500;

        private static readonly ConcurrentQueue<HowConsole.Line> Pending = new();
        private static HowLogCapture _instance;

        internal static void Install()
        {
            if (_instance != null) return;
            _instance = new HowLogCapture();
            OS.AddLogger(_instance);
            HowRoot.Instance.Updated += Flush;
        }

        internal static void Uninstall()
        {
            if (_instance == null) return;
            OS.RemoveLogger(_instance);
            _instance = null;
        }

        private static void Flush()
        {
            while (Pending.TryDequeue(out var line)) HowConsole.Write(line.Type, line.Text);
        }

        private static void Enqueue(HowConsole.LineType type, string text)
        {
            if (!HowConsole.CaptureEngineLog || Pending.Count >= MaxPending) return;
            Pending.Enqueue(new HowConsole.Line(type, text));
        }

        public override void _LogMessage(string message, bool error)
            => Enqueue(error ? HowConsole.LineType.Error : HowConsole.LineType.Log, message.TrimEnd('\n'));

        public override void _LogError(string function, string file, int line, string code, string rationale,
            bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
            => Enqueue(errorType == (int)ErrorType.Warning ? HowConsole.LineType.Warning : HowConsole.LineType.Error,
                string.IsNullOrEmpty(rationale) ? code : rationale);
    }
}
