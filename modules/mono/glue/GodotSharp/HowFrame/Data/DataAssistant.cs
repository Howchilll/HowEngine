using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace HowFrame
{
    /// <summary>
    /// 数据持久化：
    /// - WriteData / ReadData：用户目录（user://）下的存档，二进制（压缩 + 混淆）或 JSON
    /// - LoadConfig：res://StreamingAssets 下的只读 JSON 配置
    /// 普通类直接可用，公共字段和属性都会保存，不需要任何标注。
    /// </summary>
    public static class DataAssistant
    {
        private static readonly JsonSerializerOptions Options = new()
        {
            IncludeFields = true,
            WriteIndented = true,
            IgnoreReadOnlyProperties = true,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Converters = { new JsonStringEnumConverter(), new Vector2Converter(), new Vector3Converter(), new ColorConverter() },
        };

        public static string ToJson(object data) => JsonSerializer.Serialize(data, Options);
        public static T FromJson<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);

        /// <summary>存档的实际磁盘路径</summary>
        public static string GetPath(string fileName, bool isJson = false, string upperPath = "")
            => Path.Combine(OS.GetUserDataDir(), upperPath ?? "", fileName + (isJson ? ".json" : ".dat"));

        /// <summary>写入存档。先写临时文件再替换，写入途中崩溃或断电不会损坏原存档。</summary>
        public static void WriteData(object data, string fileName, bool isJson = false, string upperPath = "")
        {
            string fullPath = GetPath(fileName, isJson, upperPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            byte[] bytes = Encoding.UTF8.GetBytes(ToJson(data));
            if (!isJson) bytes = Pack(bytes);
            string tempPath = fullPath + ".tmp";
            File.WriteAllBytes(tempPath, bytes);
            File.Move(tempPath, fullPath, overwrite: true);
        }

        /// <summary>读取存档；不存在或损坏时返回 default（损坏会记录错误）</summary>
        public static T ReadData<T>(string fileName, bool isJson = false, string upperPath = "")
        {
            string fullPath = GetPath(fileName, isJson, upperPath);
            if (!File.Exists(fullPath)) return default;
            try
            {
                byte[] bytes = File.ReadAllBytes(fullPath);
                if (!isJson) bytes = Unpack(bytes);
                return FromJson<T>(Encoding.UTF8.GetString(bytes));
            }
            catch (Exception e)
            {
                HowLog.Error($"DataAssistant: 读取存档失败 {fullPath}\n{e.Message}");
                return default;
            }
        }

        public static bool HasData(string fileName, bool isJson = false, string upperPath = "")
            => File.Exists(GetPath(fileName, isJson, upperPath));

        /// <summary>删除存档，返回是否删除了文件</summary>
        public static bool DeleteData(string fileName, bool isJson = false, string upperPath = "")
        {
            if (!HasData(fileName, isJson, upperPath)) return false;
            File.Delete(GetPath(fileName, isJson, upperPath));
            return true;
        }

        /// <summary>读取 StreamingAssets 下的 JSON 配置（fileName 不带扩展名），全平台可用</summary>
        public static T LoadConfig<T>(string fileName)
        {
            string json = AssetAssistant.ImportText(fileName + ".json");
            if (string.IsNullOrEmpty(json)) return default;
            try
            {
                return FromJson<T>(json);
            }
            catch (JsonException e)
            {
                HowLog.Error($"DataAssistant: 配置解析失败 {fileName}.json\n{e.Message}");
                return default;
            }
        }

        // 只是防止随手打开修改，不是加密
        private static readonly byte[] DataKey = { 0x3A, 0x7F, 0x1C, 0xD5 };

        private static byte[] Pack(byte[] data)
        {
            using var output = new MemoryStream();
            using (var brotli = new BrotliStream(output, CompressionLevel.Fastest)) brotli.Write(data);
            return Xor(output.ToArray());
        }

        private static byte[] Unpack(byte[] data)
        {
            using var brotli = new BrotliStream(new MemoryStream(Xor(data)), CompressionMode.Decompress);
            using var output = new MemoryStream();
            brotli.CopyTo(output);
            return output.ToArray();
        }

        private static byte[] Xor(byte[] data)
        {
            for (int i = 0; i < data.Length; i++) data[i] ^= DataKey[i % DataKey.Length];
            return data;
        }

        // Godot 的数学类型存成数组，如 [1, 2, 3]
        private static float[] ReadFloats(ref Utf8JsonReader reader, int min)
        {
            var values = JsonSerializer.Deserialize<float[]>(ref reader);
            return values?.Length >= min ? values : throw new JsonException($"需要至少 {min} 个数字");
        }

        private static void WriteFloats(Utf8JsonWriter writer, params ReadOnlySpan<float> values)
        {
            writer.WriteStartArray();
            foreach (float value in values) writer.WriteNumberValue(value);
            writer.WriteEndArray();
        }

        private sealed class Vector2Converter : JsonConverter<Vector2>
        {
            public override Vector2 Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
                => ReadFloats(ref reader, 2) is var v ? new Vector2(v[0], v[1]) : default;
            public override void Write(Utf8JsonWriter writer, Vector2 v, JsonSerializerOptions options)
                => WriteFloats(writer, (float)v.X, (float)v.Y);
        }

        private sealed class Vector3Converter : JsonConverter<Vector3>
        {
            public override Vector3 Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
                => ReadFloats(ref reader, 3) is var v ? new Vector3(v[0], v[1], v[2]) : default;
            public override void Write(Utf8JsonWriter writer, Vector3 v, JsonSerializerOptions options)
                => WriteFloats(writer, (float)v.X, (float)v.Y, (float)v.Z);
        }

        /// <summary>颜色写成 "#RRGGBBAA"</summary>
        private sealed class ColorConverter : JsonConverter<Color>
        {
            public override Color Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
                => Color.FromHtml(reader.GetString());
            public override void Write(Utf8JsonWriter writer, Color c, JsonSerializerOptions options)
                => writer.WriteStringValue("#" + c.ToHtml());
        }
    }

    /// <summary>
    /// 单个存档对象：首次访问时读取，没有存档时用默认值。
    /// <code>public static readonly SaveFile&lt;Settings&gt; Settings = new("Settings");</code>
    /// </summary>
    public sealed class SaveFile<T>(string fileName, bool isJson = false) where T : class, new()
    {
        private T _value;

        public T Value => _value ??= DataAssistant.ReadData<T>(fileName, isJson) ?? new T();

        public void Save() => DataAssistant.WriteData(Value, fileName, isJson);

        /// <summary>恢复默认值并删除存档文件</summary>
        public void Reset()
        {
            _value = new T();
            DataAssistant.DeleteData(fileName, isJson);
        }
    }
}
