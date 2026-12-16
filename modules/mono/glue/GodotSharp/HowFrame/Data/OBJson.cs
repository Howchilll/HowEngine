using System;
using System.Collections.Generic;
using System.Dynamic;
using System.IO;
using System.Text.Json.Nodes;
using Godot;

namespace HowFrame
{
    /// <summary>用 dynamic 直接读写 JSON：<c>dynamic cfg = new OBJson(path); int hp = cfg.player.hp;</c></summary>
    public class OBJson : DynamicObject
    {
        private JsonNode _data;

        public OBJson() => _data = new JsonObject();
        private OBJson(JsonNode data) => _data = data;

        /// <param name="jsonPath">支持 res:// 和 user:// 路径，也支持磁盘路径</param>
        public OBJson(string jsonPath)
        {
            if (Godot.FileAccess.FileExists(jsonPath)) _data = JsonNode.Parse(Godot.FileAccess.GetFileAsString(jsonPath));
            else HowLog.Warning($"OBJson: 文件不存在 {jsonPath}");
            _data ??= new JsonObject();
        }

        public JsonNode Raw => _data;

        public static OBJson Parse(string json) => new(JsonNode.Parse(json));

        public override bool TryGetMember(GetMemberBinder binder, out object result)
        {
            result = _data is JsonObject obj && obj.TryGetPropertyValue(binder.Name, out var value) ? Wrap(value) : null;
            return true;
        }

        public override bool TrySetMember(SetMemberBinder binder, object value)
        {
            if (_data is not JsonObject) _data = new JsonObject();
            _data[binder.Name] = value switch
            {
                null => null,
                OBJson other => other._data.DeepClone(),
                JsonNode node => node.DeepClone(),
                _ => JsonNode.Parse(DataAssistant.ToJson(value)),
            };
            return true;
        }

        public override bool TryGetIndex(GetIndexBinder binder, object[] indexes, out object result)
        {
            result = null;
            if (indexes.Length != 1) return false;
            switch (indexes[0])
            {
                case int index when _data is JsonArray array: result = Wrap(array[index]); return true;
                case string key when _data is JsonObject obj: result = Wrap(obj[key]); return true;
                default: return false;
            }
        }

        public void Save(string path) => File.WriteAllText(ProjectSettings.GlobalizePath(path), _data.ToJsonString(new() { WriteIndented = true }));

        public override string ToString() => _data.ToJsonString();

        private static object Wrap(JsonNode node)
        {
            if (node is not JsonValue value) return node == null ? null : new OBJson(node);
            if (value.TryGetValue(out bool b)) return b;
            if (value.TryGetValue(out int i)) return i;
            if (value.TryGetValue(out long l)) return l;
            if (value.TryGetValue(out double d)) return d;
            return value.TryGetValue(out string s) ? s : node.ToString();
        }
    }

    /// <summary>按名字取已加载的 JSON 资源，返回可自由修改的副本</summary>
    public static class JObjAssistant
    {
        private static readonly Dictionary<string, JsonNode> Cache = new();

        public static JsonObject Get(string name)
        {
            if (!Cache.TryGetValue(name, out var node))
            {
                var asset = AssetAssistant.AddressableGet<Json>(name);
                if (asset == null) return new JsonObject();
                Cache[name] = node = JsonNode.Parse(Json.Stringify(asset.Data));
            }
            return (JsonObject)node.DeepClone();
        }
    }
}
