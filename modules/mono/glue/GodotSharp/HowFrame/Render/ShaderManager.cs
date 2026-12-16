using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace HowFrame
{
    /// <summary>
    /// 着色器 / 材质管理器：
    /// - Shader 字典：按名字取 Shader（字典 → AssetAssistant 缓存）；
    /// - 材质字典：用 key 管理 ShaderMaterial，可从 Shader 新建、从已有材质克隆、登记外部材质；
    /// - 按字符串改参数：key 是材质 key 时改这一个材质，是 Shader 名时改字典里所有用这个 Shader 的材质。
    /// Godot 运行时修改材质不会写回资源文件，所以不需要 Unity 版的快照与还原。
    /// </summary>
    public static class ShaderManager
    {
        private static readonly Dictionary<string, Shader> ShaderDic = new();
        private static readonly Dictionary<string, ShaderMaterial> Materials = new();
        private static readonly HashSet<string> Warned = new();

        public static IReadOnlyDictionary<string, Shader> Shaders => ShaderDic;
        public static IEnumerable<string> MaterialKeys => Materials.Keys;

        #region Shader 与材质字典

        public static void RegisterShader(string key, Shader shader)
        {
            if (shader != null && !string.IsNullOrEmpty(key)) ShaderDic[key] = shader;
        }

        public static bool TryGetShader(string name, out Shader shader)
        {
            shader = null;
            if (string.IsNullOrEmpty(name)) return false;
            if (ShaderDic.TryGetValue(name, out shader)) return true;
            if (!AssetAssistant.TryAddressableGet(name, out shader)) return false;
            ShaderDic[name] = shader;
            return true;
        }

        public static Shader GetShader(string name)
        {
            if (!TryGetShader(name, out var shader)) WarnOnce($"没有找到 Shader: {name}");
            return shader;
        }

        /// <summary>用 Shader 新建材质并登记</summary>
        public static ShaderMaterial CreateMaterial(string key, string shaderName)
            => GetShader(shaderName) is { } shader ? CreateMaterial(key, shader) : null;

        public static ShaderMaterial CreateMaterial(string key, Shader shader) => Materials[key] = new ShaderMaterial { Shader = shader };

        /// <summary>克隆材质（来源为材质 key、缓存里的材质名或 Shader 名）并以 newKey 登记</summary>
        public static ShaderMaterial CloneMaterial(string newKey, string sourceKey)
        {
            if (TryGetMaterial(sourceKey, out var source)) return CloneMaterial(newKey, source);
            if (TryGetShader(sourceKey, out var shader)) return CreateMaterial(newKey, shader);
            WarnOnce($"克隆失败：没有名为 {sourceKey} 的材质或 Shader");
            return null;
        }

        public static ShaderMaterial CloneMaterial(string newKey, ShaderMaterial source) => Materials[newKey] = (ShaderMaterial)source.Duplicate();

        /// <summary>登记一个外部材质（例如场景里某个物体正在用的材质）</summary>
        public static void RegisterMaterial(string key, ShaderMaterial material)
        {
            if (material != null && !string.IsNullOrEmpty(key)) Materials[key] = material;
        }

        public static bool TryGetMaterial(string key, out ShaderMaterial material)
        {
            material = null;
            if (string.IsNullOrEmpty(key)) return false;
            if (Materials.TryGetValue(key, out material)) return true;
            if (!AssetAssistant.TryAddressableGet(key, out material)) return false;
            Materials[key] = material;
            return true;
        }

        public static ShaderMaterial GetMaterial(string key)
        {
            if (!TryGetMaterial(key, out var material)) WarnOnce($"没有找到材质: {key}");
            return material;
        }

        /// <summary>把字典里的材质赋给 3D 物体</summary>
        public static bool Apply(GeometryInstance3D instance, string materialKey)
        {
            if (instance == null || !TryGetMaterial(materialKey, out var material)) return false;
            instance.MaterialOverride = material;
            return true;
        }

        /// <summary>把字典里的材质赋给 2D / UI 物体</summary>
        public static bool Apply(CanvasItem item, string materialKey)
        {
            if (item == null || !TryGetMaterial(materialKey, out var material)) return false;
            item.Material = material;
            return true;
        }

        public static void ReleaseMaterial(string key) => Materials.Remove(key);
        public static void ReleaseAllMaterials() => Materials.Clear();

        #endregion

        #region 改参数

        /// <summary>key 对应的材质：是材质 key 时就是它；否则当作 Shader 名，返回所有用它的材质</summary>
        public static List<ShaderMaterial> Resolve(string key)
        {
            if (TryGetMaterial(key, out var material)) return new List<ShaderMaterial> { material };
            return TryGetShader(key, out var shader) ? Materials.Values.Where(m => m.Shader == shader).ToList() : new List<ShaderMaterial>();
        }

        /// <summary>设置参数，返回修改的材质数量</summary>
        public static int Set(string key, string parameter, Variant value)
        {
            var targets = Resolve(key);
            if (targets.Count == 0) WarnOnce($"没有名为 {key} 的材质或 Shader");
            foreach (var target in targets) target.SetShaderParameter(parameter, value);
            return targets.Count;
        }

        public static int SetFloat(string key, string parameter, float value) => Set(key, parameter, value);
        public static int SetInt(string key, string parameter, int value) => Set(key, parameter, value);
        public static int SetBool(string key, string parameter, bool value) => Set(key, parameter, value);
        public static int SetColor(string key, string parameter, Color value) => Set(key, parameter, value);
        public static int SetVector(string key, string parameter, Vector4 value) => Set(key, parameter, value);
        public static int SetTexture(string key, string parameter, Texture2D value) => Set(key, parameter, value);

        /// <summary>读取参数；材质没有单独设置时返回着色器里的默认值</summary>
        public static Variant Get(string key, string parameter)
        {
            if (Resolve(key).FirstOrDefault() is not { } material) return default;
            var value = material.GetShaderParameter(parameter);
            return value.VariantType != Variant.Type.Nil ? value
                : RenderingServer.ShaderGetParameterDefault(material.Shader.GetRid(), parameter);
        }

        /// <summary>按着色器里声明的类型解析字符串并设置：1.5 / 3 / true / #FF8800 / 1,2,3 / 贴图名</summary>
        public static bool TrySetFromString(string key, string parameter, string value, out string error)
        {
            error = null;
            if (Resolve(key).FirstOrDefault() is not { } material)
            {
                error = $"没有名为 {key} 的材质或 Shader";
                return false;
            }
            var info = material.Shader.GetShaderUniformList().Select(u => u.AsGodotDictionary())
                .FirstOrDefault(u => u["name"].AsString() == parameter);
            if (info == null)
            {
                error = $"{key} 没有参数 {parameter}";
                return false;
            }
            var type = (Variant.Type)info["type"].AsInt32();
            if (!TryParse(value, type, out var parsed))
            {
                error = $"无法把 \"{value}\" 解析为 {type}";
                return false;
            }
            Set(key, parameter, parsed);
            return true;
        }

        /// <summary>设置全局参数（项目设置 > 全局着色器参数 里声明过的）</summary>
        public static void SetGlobal(string parameter, Variant value) => RenderingServer.GlobalShaderParameterSet(parameter, value);

        public static bool TrySetGlobalFromString(string parameter, string value, out string error)
        {
            error = null;
            var setting = ProjectSettings.GetSetting("shader_globals/" + parameter);
            if (setting.VariantType != Variant.Type.Dictionary)
            {
                error = $"没有声明全局参数 {parameter}";
                return false;
            }
            var type = setting.AsGodotDictionary()["value"].VariantType;
            if (!TryParse(value, type, out var parsed))
            {
                error = $"无法把 \"{value}\" 解析为 {type}";
                return false;
            }
            SetGlobal(parameter, parsed);
            return true;
        }

        private static bool TryParse(string value, Variant.Type type, out Variant result)
        {
            result = default;
            switch (type)
            {
                case Variant.Type.Float:
                    if (!TryFloats(value, 1, out var f)) return false;
                    result = f[0];
                    return true;
                case Variant.Type.Int:
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i)) return false;
                    result = i;
                    return true;
                case Variant.Type.Bool:
                    if (!HowConsole.TryConvert(value, typeof(bool), out object b)) return false;
                    result = (bool)b;
                    return true;
                case Variant.Type.Color:
                    if (Color.HtmlIsValid(value)) { result = Color.FromHtml(value); return true; }
                    if (!TryFloats(value, 3, out var c)) return false;
                    result = new Color(c[0], c[1], c[2], c.Length > 3 ? c[3] : 1f);
                    return true;
                case Variant.Type.Vector2:
                    if (!TryFloats(value, 2, out var v2)) return false;
                    result = new Vector2(v2[0], v2[1]);
                    return true;
                case Variant.Type.Vector3:
                    if (!TryFloats(value, 3, out var v3)) return false;
                    result = new Vector3(v3[0], v3[1], v3[2]);
                    return true;
                case Variant.Type.Vector4:
                    if (!TryFloats(value, 4, out var v4)) return false;
                    result = new Vector4(v4[0], v4[1], v4[2], v4[3]);
                    return true;
                case Variant.Type.Object:
                    if (!AssetAssistant.TryAddressableGet<Texture2D>(value, out var texture)) return false;
                    result = texture;
                    return true;
                default:
                    return false;
            }
        }

        private static bool TryFloats(string value, int min, out float[] result)
        {
            string[] parts = value.Split(',');
            result = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out result[i])) return false;
            return parts.Length >= min;
        }

        #endregion

        private static void WarnOnce(string message)
        {
            if (Warned.Add(message)) HowLog.Warning("[ShaderManager] " + message);
        }

        public static void Wake() { }
    }
}
