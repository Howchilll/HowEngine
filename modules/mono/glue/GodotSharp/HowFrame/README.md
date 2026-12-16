# HowFrame

HowEngine 自带的 C# 游戏框架，从 Unity 版移植。新建 C# 项目自动引用，`using HowFrame; using HowEnum;` 即可使用。
不需要时在 csproj 里设 `<DisableHowFrame>true</DisableHowFrame>`。

| 模块 | 类 |
|---|---|
| 启动 | `GameInit`（继承后挂到启动场景）、`HowInit` |
| 资源 | `AssetAssistant`：`res://GameRes/<标签>/` 按文件夹加载、按文件名取 |
| 界面 | `UIManager`（层级 + 导航栈）、`PanelBase` |
| 多语言 | `LangManager`，文件为 `StreamingAssets/Languages/{语言}_{模块}_Lang.json` |
| 音频 / 输入 | `AudioManager`、`InputAssistant`、`KeyAssistant`（改键） |
| 数据 | `DataAssistant`、`SaveFile<T>`、`OBJson`、`JObjAssistant` |
| 事件 / 属性 | `EventAssistant`、`PropertyAssistant`、`Ref<T>` 等 |
| 协程 / 更新 / 线程 | `node.StartCoroutine`、`CoroutineAssistant`、`UpdateAssistant`、`HowNode`、`ThreadAssistant` |
| 渲染 | `ShaderManager`、`CameraEffect`、`LineManager` |
| 其他 | `HowConsole`、`SceneLoadAssistant`、`TimeAssistant`、`ObjectPool`、`RayManager`、`AreaManager`、各类容器 |

编辑器工具在 项目 > 工具 > HowFrame，也可用命令行：
`HowEngine --headless --editor --path 项目 -- --howframe=generate,check`

测试项目在 `misc/howframe_tests`。改动本框架后运行 `modules/mono/build_scripts/build_assemblies.py`，并清除 `~/.nuget/packages/howframe` 缓存（版本号不变时 NuGet 不会更新）。
