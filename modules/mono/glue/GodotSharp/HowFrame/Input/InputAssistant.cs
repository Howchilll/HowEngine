using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using HowEnum;

namespace HowFrame
{
    public readonly record struct InputContext(string Map, string Action, InputEvent Event, float Strength);

    /// <summary>
    /// 输入助手，基于 Godot 的 InputMap。动作命名为 "Map/Action"（如 Player/Fire），可在项目设置的输入映射里配置，也可用 Register 在代码里声明。
    /// Map 可整体启用或禁用；InputType 会随玩家最后使用的设备自动变化。
    /// </summary>
    public static partial class InputAssistant
    {
        /// <summary>当前输入设备（可订阅 OnChanged）</summary>
        public static readonly Ref<EnumKey<InputEnum.Tag>> InputType = new(InputEnum.MouseKeyboard);

        private sealed record Binding(Action<InputContext> Performed, Action<InputContext> Canceled);

        private static readonly HashSet<string> DisabledMaps = new();
        private static readonly Dictionary<(string map, string action), List<Binding>> Bindings = new();
        private static InputNode _node;

        private static string Full(string map, string action) => string.IsNullOrEmpty(map) ? action : $"{map}/{action}";

        #region Map 管理

        public static void EnableMap(string map) => DisabledMaps.Remove(map);
        public static void DisableMap(string map) => DisabledMaps.Add(map);
        public static bool IsMapEnabled(string map) => !DisabledMaps.Contains(map);
        public static void EnableMap(EnumKeyBase map) => EnableMap(map.name);
        public static void DisableMap(EnumKeyBase map) => DisableMap(map.name);
        public static bool IsMapEnabled(EnumKeyBase map) => IsMapEnabled(map.name);

        #endregion

        #region 动作

        /// <summary>在代码里声明动作；项目设置里已有同名动作时不覆盖</summary>
        public static void Register(string map, string action, params InputEvent[] events)
        {
            string name = Full(map, action);
            if (InputMap.HasAction(name)) return;
            InputMap.AddAction(name, 0.2f);
            foreach (var e in events) InputMap.ActionAddEvent(name, e);
        }

        public static InputEvent Key(Key key) => new InputEventKey { PhysicalKeycode = key };
        public static InputEvent Mouse(MouseButton button) => new InputEventMouseButton { ButtonIndex = button };
        public static InputEvent Pad(JoyButton button) => new InputEventJoypadButton { ButtonIndex = button, Device = -1 };
        public static InputEvent PadAxis(JoyAxis axis, float direction) => new InputEventJoypadMotion { Axis = axis, AxisValue = direction, Device = -1 };

        /// <param name="performed">按下时触发</param>
        /// <param name="canceled">松开时触发</param>
        public static void BindAction(string map, string action, Action<InputContext> performed, Action<InputContext> canceled = null)
        {
            if (!InputMap.HasAction(Full(map, action)))
            {
                HowLog.Warning($"[InputAssistant] 动作不存在 {Full(map, action)}");
                return;
            }
            Wake();
            if (!Bindings.TryGetValue((map, action), out var list)) Bindings[(map, action)] = list = new List<Binding>();
            var binding = new Binding(performed, canceled);
            if (!list.Contains(binding)) list.Add(binding);
        }

        public static void UnbindAction(string map, string action, Action<InputContext> performed, Action<InputContext> canceled = null)
        {
            if (Bindings.TryGetValue((map, action), out var list)) list.RemoveAll(b => b.Performed == performed && (canceled == null || b.Canceled == canceled));
        }

        public static void BindAction(EnumKeyBase map, EnumKeyBase action, Action<InputContext> performed, Action<InputContext> canceled = null)
            => BindAction(map.name, action.name, performed, canceled);

        public static void UnbindAction(EnumKeyBase map, EnumKeyBase action, Action<InputContext> performed, Action<InputContext> canceled = null)
            => UnbindAction(map.name, action.name, performed, canceled);

        public static bool IsPressed(string map, string action) => IsMapEnabled(map) && Godot.Input.IsActionPressed(Full(map, action));
        public static bool IsJustPressed(string map, string action) => IsMapEnabled(map) && Godot.Input.IsActionJustPressed(Full(map, action));

        public static float ReadAxis(string map, string negative, string positive)
            => IsMapEnabled(map) ? Godot.Input.GetAxis(Full(map, negative), Full(map, positive)) : 0f;

        /// <summary>读取方向输入，动作名为 {action}Left / Right / Up / Down</summary>
        public static Vector2 ReadVector(string map, string action) => IsMapEnabled(map)
            ? Godot.Input.GetVector(Full(map, action + "Left"), Full(map, action + "Right"), Full(map, action + "Up"), Full(map, action + "Down"))
            : Vector2.Zero;

        #endregion

        public static void Wake()
        {
            if (GodotObject.IsInstanceValid(_node)) return;
            _node = new InputNode { Name = "InputAssistant" };
            HowRoot.Instance.AddChild(_node);
            PropertyAssistant.SetObj(GlobalEventEnum.InputTypeChange, InputType);
        }

        private partial class InputNode : Node
        {
            private const float StickThreshold = 0.4f;

            public override void _Input(InputEvent e)
            {
                var type = e switch
                {
                    InputEventJoypadButton => InputEnum.GamePad,
                    InputEventJoypadMotion m => Math.Abs(m.AxisValue) > StickThreshold ? InputEnum.GamePad : null,
                    InputEventKey or InputEventMouse => InputEnum.MouseKeyboard,
                    InputEventScreenTouch or InputEventScreenDrag => InputEnum.Touch,
                    _ => null,
                };
                if (type != null) InputType.Value = type;
            }

            // 界面没有处理掉的输入才会到这里，点按钮不会误触发游戏动作
            public override void _UnhandledInput(InputEvent e)
            {
                if (e.IsEcho() || Bindings.Count == 0) return;
                foreach (var ((map, action), list) in Bindings.ToArray())
                {
                    if (list.Count == 0 || !IsMapEnabled(map)) continue;
                    string name = Full(map, action);
                    bool pressed = e.IsActionPressed(name);
                    if (!pressed && !e.IsActionReleased(name)) continue;
                    var context = new InputContext(map, action, e, e.GetActionStrength(name));
                    foreach (var binding in list.ToArray())
                    {
                        try { (pressed ? binding.Performed : binding.Canceled)?.Invoke(context); }
                        catch (Exception ex) { HowLog.Exception(ex); }
                    }
                }
            }
        }
    }

    /// <summary>键盘改键：修改 InputMap 里的键盘按键，并存到用户目录，启动时调用 Load 恢复。</summary>
    public static class KeyAssistant
    {
        private const string FileName = "KeyData";

        /// <summary>动作全名（如 Player/Fire）→ 玩家改过的按键</summary>
        public static Dictionary<string, Key> Keys { get; private set; } = new();

        public static Key GetKey(string action) => InputMap.ActionGetEvents(action).OfType<InputEventKey>().FirstOrDefault()?.PhysicalKeycode ?? Key.None;

        public static void ChangeKey(string action, Key newKey)
        {
            if (!InputMap.HasAction(action)) return;
            foreach (var e in InputMap.ActionGetEvents(action).OfType<InputEventKey>().ToList()) InputMap.ActionEraseEvent(action, e);
            InputMap.ActionAddEvent(action, InputAssistant.Key(newKey));
            Keys[action] = newKey;
        }

        public static void SaveKey() => DataAssistant.WriteData(Keys, FileName);

        public static void Load()
        {
            foreach (var (action, key) in DataAssistant.ReadData<Dictionary<string, Key>>(FileName) ?? new()) ChangeKey(action, key);
        }
    }
}
