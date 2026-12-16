using System;
using System.Collections;
using System.Collections.Generic;
using Godot;

namespace HowFrame
{
    /// <summary>线条样式。Time：0 = 只显示一帧，大于 0 = 显示若干秒，小于 0 = 一直显示直到 Kill</summary>
    public record LineData(string Name, Color StartColor, Color EndColor, float StartWidth = 4f, float EndWidth = 4f, float Time = 0.2f);

    /// <summary>
    /// 2D 线条绘制与回收（激光、弹道、绳索）。DrawLine 画静态线，DrawRope 的端点每帧跟随节点移动。
    /// </summary>
    public static class LineManager
    {
        private sealed class Entry
        {
            public Line2D Line;
            public Coroutine Routine;
        }

        private static readonly Dictionary<string, List<Entry>> Active = new();
        private static readonly Stack<Line2D> Pool = new();

        /// <summary>线条的父节点；为空时挂在当前场景下</summary>
        public static Node Parent { get; set; }

        public static Line2D DrawLine(LineData data, params Vector2[] points)
        {
            if (points == null || points.Length < 2) return null;
            var entry = Create(data);
            entry.Line.Points = points;
            if (data.Time >= 0) entry.Routine = entry.Line.StartCoroutine(Expire(data, entry));
            return entry.Line;
        }

        public static Line2D DrawRope(LineData data, params Node2D[] points)
        {
            if (points == null || points.Length < 2) return null;
            var entry = Create(data);
            entry.Routine = entry.Line.StartCoroutine(Follow(data, entry, points));
            return entry.Line;
        }

        /// <summary>移除某个名字的全部线条</summary>
        public static void Kill(string name)
        {
            if (!Active.Remove(name, out var entries)) return;
            foreach (var entry in entries) Release(entry);
        }

        public static void KillAll()
        {
            foreach (string name in new List<string>(Active.Keys)) Kill(name);
        }

        private static Entry Create(LineData data)
        {
            Line2D line = null;
            while (line == null && Pool.TryPop(out var pooled))
                if (GodotObject.IsInstanceValid(pooled)) line = pooled;
            line ??= new Line2D { BeginCapMode = Line2D.LineCapMode.Round, EndCapMode = Line2D.LineCapMode.Round };

            float width = Math.Max(data.StartWidth, data.EndWidth);
            var curve = new Curve();
            curve.AddPoint(new Vector2(0, data.StartWidth / width));
            curve.AddPoint(new Vector2(1, data.EndWidth / width));
            line.Width = width;
            line.WidthCurve = curve;
            line.Gradient = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { data.StartColor, data.EndColor } };

            (GodotObject.IsInstanceValid(Parent) ? Parent : HowRoot.Tree.CurrentScene).AddChild(line);
            var entry = new Entry { Line = line };
            if (!Active.TryGetValue(data.Name, out var list)) Active[data.Name] = list = new List<Entry>();
            list.Add(entry);
            return entry;
        }

        private static void Release(Entry entry)
        {
            if (entry.Routine != null) entry.Routine.Finished = true;
            if (!GodotObject.IsInstanceValid(entry.Line)) return;
            entry.Line.ClearPoints();
            entry.Line.GetParent()?.RemoveChild(entry.Line);
            Pool.Push(entry.Line);
        }

        private static void Finish(LineData data, Entry entry)
        {
            if (Active.TryGetValue(data.Name, out var list)) list.Remove(entry);
            Release(entry);
        }

        private static IEnumerator Expire(LineData data, Entry entry)
        {
            yield return data.Time > 0 ? new WaitForSeconds(data.Time) : null;
            Finish(data, entry);
        }

        private static IEnumerator Follow(LineData data, Entry entry, Node2D[] nodes)
        {
            var points = new Vector2[nodes.Length];
            double elapsed = 0;
            while (data.Time < 0 || elapsed <= data.Time)
            {
                if (!Array.TrueForAll(nodes, GodotObject.IsInstanceValid)) break; // 端点节点已释放
                for (int i = 0; i < nodes.Length; i++) points[i] = entry.Line.ToLocal(nodes[i].GlobalPosition);
                entry.Line.Points = points;
                yield return null;
                elapsed += HowRoot.DeltaTime;
            }
            Finish(data, entry);
        }
    }
}
