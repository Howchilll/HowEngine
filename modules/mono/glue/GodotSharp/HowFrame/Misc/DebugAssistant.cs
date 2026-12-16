using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Godot;

namespace HowFrame
{
    public enum DebugColor { White, Red, Green, Blue, Yellow, Cyan, Magenta, Gray, Black }

    /// <summary>任意对象直接 .Log()：基本类型直接打印，其他类型展开一层字段和属性。只在调试版生效。</summary>
    public static class DebugAssistant
    {
        private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly Dictionary<string, bool> TagFilter = new();

        /// <summary>按标签开关日志，默认开启</summary>
        public static void SetTag(string tag, bool enabled)
        {
            if (!string.IsNullOrEmpty(tag)) TagFilter[tag] = enabled;
        }

        public static void Log(this object obj, string prefix = "", DebugColor color = DebugColor.White, string tag = "")
        {
            if (Format(obj, prefix, tag) is not { } text) return;
            GD.PrintRich($"[color={color.ToString().ToLowerInvariant()}]{text.Replace("[", "[lb]")}[/color]");
        }

        public static void Warning(this object obj, string prefix = "", string tag = "")
        {
            if (Format(obj, prefix, tag) is { } text) HowLog.Warning(text);
        }

        public static void Error(this object obj, string prefix = "", string tag = "")
        {
            if (Format(obj, prefix, tag) is { } text) HowLog.Error(text);
        }

        private static string Format(object obj, string prefix, string tag)
        {
            if (!HowLog.IsDebug) return null;
            if (!string.IsNullOrEmpty(tag) && TagFilter.TryGetValue(tag, out bool enabled) && !enabled) return null;
            if (obj == null) return prefix + "<null>";
            if (IsSimple(obj)) return prefix + obj;

            var type = obj.GetType();
            var text = new StringBuilder($"{prefix}<{type.Name}>");
            foreach (var field in type.GetFields(Members)) text.Append($"\n  {field.Name} = {Short(field.GetValue(obj))}");
            foreach (var property in type.GetProperties(Members))
            {
                if (property.GetIndexParameters().Length > 0 || !property.CanRead) continue;
                object value;
                try { value = property.GetValue(obj); }
                catch { value = "<无法访问>"; }
                text.Append($"\n  {property.Name} = {Short(value)}");
            }
            return text.ToString();
        }

        private static bool IsSimple(object value) =>
            value.GetType().IsPrimitive || value.GetType().IsEnum || value is string or decimal or Vector2 or Vector3 or Color or HowEnum.EnumKeyBase;

        private static string Short(object value) => value == null ? "<null>" : IsSimple(value) ? value.ToString() : $"<{value.GetType().Name}>";
    }
}
