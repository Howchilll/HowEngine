namespace HowEnum
{
    /// <summary>类型安全枚举的键。具体枚举由编辑器工具（项目 > 工具 > HowFrame）生成到游戏工程里。</summary>
    public record EnumKeyBase
    {
        public string name;

        public sealed override string ToString() => name;
    }

    public record EnumKey<TTag> : EnumKeyBase
    {
        public EnumKey(string name)
        {
            this.name = name;
        }
    }

    /// <summary>当前输入设备</summary>
    public static class InputEnum
    {
        public class Tag { }

        public static readonly EnumKey<Tag> MouseKeyboard = new("MouseKeyboard");
        public static readonly EnumKey<Tag> GamePad = new("GamePad");
        public static readonly EnumKey<Tag> Touch = new("Touch");
    }

    /// <summary>框架内置的全局事件</summary>
    public static class GlobalEventEnum
    {
        public class Tag { }

        public static readonly EnumKey<Tag> InputTypeChange = new("InputTypeChange");
        public static readonly EnumKey<Tag> LanguageChange = new("LanguageChange");
    }
}
