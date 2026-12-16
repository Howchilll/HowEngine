using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HowFrame
{
    /// <summary>简单工具。Unity 的 Tag 对应 Godot 的 Group；物理层按项目设置里的层名查找。</summary>
    public static class STAssistant
    {
        public static bool HasAnyTag(this Node node, params string[] tags) => tags.Any(tag => node.IsInGroup(tag));

        /// <summary>由 3D 物理层名得到掩码；未命名的层会警告并忽略</summary>
        public static uint GetMask(params string[] layers) => MaskOf("layer_names/3d_physics", layers);

        /// <summary>由 2D 物理层名得到掩码</summary>
        public static uint GetMask2D(params string[] layers) => MaskOf("layer_names/2d_physics", layers);

        private static uint MaskOf(string setting, string[] layers)
        {
            uint mask = 0;
            foreach (string layer in layers)
            {
                int index = Enumerable.Range(1, 32).FirstOrDefault(i => ProjectSettings.GetSetting($"{setting}/layer_{i}", "").AsString() == layer);
                if (index == 0) HowLog.Warning($"STAssistant: 没有名为 {layer} 的物理层");
                else mask |= 1u << (index - 1);
            }
            return mask;
        }

        /// <summary>解析 "层1", "层2", "tags", "标签1" 形式的参数；没有写层时匹配全部层</summary>
        public static (uint mask, string[] tags) GetLayersAndTags(string[] layerAndTag)
        {
            if (layerAndTag == null || layerAndTag.Length == 0) return (uint.MaxValue, Array.Empty<string>());
            int split = Array.IndexOf(layerAndTag, "tags");
            string[] layers = split < 0 ? layerAndTag : layerAndTag[..split];
            string[] tags = split < 0 ? Array.Empty<string>() : layerAndTag[(split + 1)..];
            return (layers.Length == 0 ? uint.MaxValue : GetMask(layers), tags);
        }

        public static void Shuffle<T>(this IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Random.Shared.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        public static T RandomItem<T>(this IReadOnlyList<T> list)
        {
            if (list == null || list.Count == 0) throw new InvalidOperationException("不能从空列表里随机取元素");
            return list[Random.Shared.Next(list.Count)];
        }

        /// <summary>min（含）到 max（不含）</summary>
        public static int RandomInt(int min, int max) => Random.Shared.Next(min, max);
        public static double RandomDouble() => Random.Shared.NextDouble();
        public static bool RandomBool() => Random.Shared.Next(2) == 0;

        /// <summary>对节点及所有子节点执行</summary>
        public static void ForEachChild(this Node node, Action<Node> action)
        {
            action(node);
            foreach (var child in node.GetChildren()) child.ForEachChild(action);
        }
    }
}
