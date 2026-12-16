// 由 HowFrame 编辑器工具生成，请勿手动修改（项目 > 工具 > HowFrame > 生成代码）
namespace HowEnum
{
    /// <summary>面板场景名</summary>
    public static class UINameEnum
    {
        public class Tag { }

        public static readonly EnumKey<Tag> TestPanel = new("TestPanel");
    }

    /// <summary>语言</summary>
    public static class LangTypeEnum
    {
        public class Tag { }

        public static readonly EnumKey<Tag> Chinese = new("Chinese");
        public static readonly EnumKey<Tag> English = new("English");
    }

    /// <summary>语言模块</summary>
    public static class LangModuleEnum
    {
        public class Tag { }

        public static readonly EnumKey<Tag> UI = new("UI");
    }

    /// <summary>资源名，按标签（资源根目录下的文件夹）分组</summary>
    public static class AssetName
    {
        public static class A
        {
            public const string Label = "A";
            public const string Mat = "Mat";
            public const string OnlyA = "OnlyA";
            public const string Same = "Same";
        }

        public static class B
        {
            public const string Label = "B";
            public const string OnlyB = "OnlyB";
            public const string Same = "Same";
        }

        public static class UI
        {
            public const string Label = "UI";
            public const string TestPanel = "TestPanel";
        }
    }
}
