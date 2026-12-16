using System; using System.Collections; using System.Collections.Generic; using System.Linq; using System.Threading.Tasks;
using Godot; using HowEnum; using HowFrame;

public class Save { public int A = 1; public Vector3 V; public Color C; public List<string> L = new(); public Dictionary<string, int> D { get; set; } = new(); }
public partial class Ticker : HowNode { public int Ticks; protected override int fps => 30; protected override void OnUpdate() => Ticks++; }
public partial class Single : SingletonNode<Single> { }

public partial class Tests : GameInit
{
    int _ok, _bad;
    void Is(string name, object actual, object expected)
    {
        if (Equals(actual?.ToString(), expected?.ToString())) _ok++;
        else { _bad++; GD.PrintErr($"FAIL {name}: 实际 {actual}，期望 {expected}"); }
    }
    async Task Sec(double s) => await ToSignal(GetTree().CreateTimer(s, true, false, true), "timeout");

    protected override async void OnGameReady()
    {
        try { await RunAll(); } catch (Exception e) { _bad++; GD.PrintErr(e.ToString()); }
        GD.Print($"通过 {_ok}，失败 {_bad}");
        GetTree().Quit(_bad == 0 ? 0 : 1);
    }

    async Task RunAll()
    {
        // 初始化
        Is("init", HowInit.IsReady && HowInit.FailedModules == 0, true);
        Is("progress", Progress, 1f);
        // 容器
        var bd = new BufferDictionary<string, int>(2); bd.Add("a", 1); bd.Add("b", 2); bd.Remove("a"); bd.Add("c", 3);
        Is("BufferDictionary 删除后不误淘汰", bd.TryGetValue("b", out _) && bd.TryGetValue("c", out _), true);
        // 资源
        Is("标签", string.Join(",", AssetAssistant.LoadedLabels.OrderBy(x => x)), "A,B");
        Is("缓存", AssetAssistant.AddressableGet<Gradient>("OnlyA") != null && AssetAssistant.AddressableGet<Gradient>("OnlyB") != null, true);
        AssetAssistant.ReleaseLabels("B");
        Is("卸载 B", AssetAssistant.TryAddressableGet<Gradient>("OnlyB", out _), false);
        Is("卸载后 A 仍在", AssetAssistant.TryAddressableGet<Gradient>("Same", out _), true);
        await Task.WhenAll(AssetAssistant.LoadLabelsAsync("UI"), AssetAssistant.LoadLabelsAsync("UI", "B"));
        Is("并发加载", AssetAssistant.IsLabelLoaded("UI") && AssetAssistant.TryAddressableGet<PackedScene>("TestPanel", out _), true);
        // 语言 + 界面
        await LangManager.SetLanguage(LangTypeEnum.Chinese);
        UIManager.Push(UINameEnum.TestPanel);
        var panel = UIManager.Get<TestPanel>("TestPanel");
        Is("lang 元数据", panel.Text, "你好");
        await LangManager.SetLanguage("English"); Is("切换语言", panel.Text, "Hello");
        Is("缺失 key", LangManager.GetLangContent("UI", "Nope"), "Nope"); Is("缺失计数", LangManager.MissingCount, 1);
        await LangManager.SetLanguage("Klingon"); Is("未知语言回退", LangManager.CurrentLanguage.Value, "English");
        panel.ClickGo(); Is("生成的回调", panel.Clicks, 1);
        UIManager.Show("TestPanel", (object)"参数"); Is("参数", panel.Param, "参数");
        Is("Back", UIManager.Back(), true); Is("隐藏", UIManager.Check("TestPanel"), false);
        UIManager.Show("TestPanel"); UIManager.Hide(true, "TestPanel"); await Sec(0.05); Is("销毁", IsInstanceValid(panel), false);
        // 存档
        var save = new SaveFile<Save>("T"); save.Reset(); save.Value.A = 7; save.Value.V = new(1, 2.5f, 3); save.Value.C = Colors.Red; save.Value.L.Add("中文"); save.Value.D["k"] = 9; save.Save();
        var back = DataAssistant.ReadData<Save>("T"); Is("存档", $"{back.A} {back.V} {back.C.ToHtml()} {back.L[0]} {back.D["k"]}", $"7 {new Vector3(1, 2.5f, 3)} ff0000ff 中文 9");
        System.IO.File.WriteAllText(DataAssistant.GetPath("T"), "坏档"); Is("损坏存档返回默认", DataAssistant.ReadData<Save>("T") == null, true);
        DataAssistant.WriteData(back, "J", true, "sub"); Is("JSON 存档", DataAssistant.ReadData<Save>("J", true, "sub").A, 7); DataAssistant.DeleteData("J", true, "sub"); save.Reset(); Is("删除", DataAssistant.HasData("T"), false);
        dynamic cfg = new OBJson("res://StreamingAssets/Config/Cfg.json"); int hp = cfg.player.hp; string tag = cfg.player.tags[1]; double ratio = cfg.ratio; Is("OBJson", $"{hp} {tag} {ratio}", "42 b 1.5");
        cfg.player.hp = 50; Is("OBJson 写", (int)cfg.player.hp, 50);
        // 协程
        var log = new List<string>(); var co = this.StartCoroutine(Outer(log)); await Sec(0.6); Is("协程顺序", string.Join(",", log), "1,in1,in2,2,task,until,3"); Is("协程结束", co.Finished, true);
        var node = new Node(); AddChild(node); int n = 0; node.StartCoroutine(Forever(() => n++)); await Sec(0.1); node.Free(); int at = n; await Sec(0.1); Is("节点释放后协程停止", n == at && n > 0, true);
        int loops = 0, done = 0; CoroutineAssistant.StartLoop("l", 3, 0.03f, () => loops++, null, () => done++); await Sec(0.3); Is("有限循环", $"{loops} {done}", "3 1");
        CoroutineAssistant.DelayInvoke("d", 0.05f, () => done = 99); CoroutineAssistant.Stop("d"); await Sec(0.15); Is("取消延时", done, 1);
        // 更新
        var ticker = new Ticker(); AddChild(ticker); int u = 0, sys = 0; var h = new UpdateHelper(60); h.OnUpdate += () => u++; var hs = new UpdateHelper(60, true); hs.OnUpdate += () => sys++;
        await Sec(1.0); ticker.QueueFree(); h.Dispose(); hs.Dispose();
        Is("30Hz", Math.Abs(ticker.Ticks - 30) <= 3, true); Is("60Hz", Math.Abs(u - 60) <= 4, true); Is("后台线程更新", sys > 30, true);
        await Sec(0.1); int u2 = u; await Sec(0.1); Is("Dispose 后停止", u == u2, true);
        // 线程
        int main = System.Environment.CurrentManagedThreadId, ran = 0; await Task.Run(() => HowRoot.RunOnMainThread(() => ran = System.Environment.CurrentManagedThreadId)); await Sec(0.05); Is("主线程派发", ran, main);
        // 单例 / 对象池
        AddChild(new Single()); AddChild(new Single()); await Sec(0.05); Is("单例", GetChildren().OfType<Single>().Count(), 1);
        var pool = new ObjectPool<Node3D>(() => new Node3D(), preload: 2); var x = pool.Get(this); pool.Put(x); pool.Put(x); Is("对象池防重复归还", pool.FreeCount, 2); pool.Dispose();
        // 时间
        Is("TimeToString", TimeAssistant.TimeToString(3661.5f), "01:01:01.500"); Is("StringToTime", TimeAssistant.StringToTime("01:02.250"), 62250);
        TimeAssistant.SetTimeScale(0.2f); await Sec(0.05); TimeAssistant.SetTimeScale(1f, 0.1f); await Sec(0.3); Is("时间缩放", Engine.TimeScale, 1);
        // 输入
        InputAssistant.Register("P", "Fire", InputAssistant.Key(Key.J)); int fired = 0; InputAssistant.BindAction("P", "Fire", c => fired++, c => fired += 10);
        await Press(Key.J); Is("按下 / 松开", fired, 11); InputAssistant.DisableMap("P"); await Press(Key.J); Is("禁用 Map", fired, 11); InputAssistant.EnableMap("P");
        KeyAssistant.ChangeKey("P/Fire", Key.K); KeyAssistant.SaveKey(); await Press(Key.J); Is("改键后旧键失效", fired, 11); await Press(Key.K); Is("改键后新键", fired, 22);
        KeyAssistant.ChangeKey("P/Fire", Key.L); KeyAssistant.Load(); Is("改键存档", KeyAssistant.GetKey("P/Fire"), Key.K); DataAssistant.DeleteData("KeyData");
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = true }); await Sec(0.05); Is("手柄识别", InputAssistant.InputType.Value.name, "GamePad");
        // 着色器
        ShaderManager.CreateMaterial("m1", "Mat"); ShaderManager.CloneMaterial("m2", "m1"); Is("默认参数", ShaderManager.Get("m1", "power").AsSingle(), 2f);
        Is("按 Shader 名批量改", ShaderManager.SetFloat("Mat", "power", 5f), 2); Is("克隆体参数", ShaderManager.Get("m2", "power").AsSingle(), 5f);
        Is("字符串设颜色", ShaderManager.TrySetFromString("m1", "tint", "#00FF00", out _), true); Is("错误参数", ShaderManager.TrySetFromString("m1", "xx", "1", out _), false);
        // 物理检测
        for (int i = 0; i < 3; i++) { var b = new StaticBody3D { CollisionLayer = 2, Position = new Vector3(i * 3, 0, 0) }; b.AddChild(new CollisionShape3D { Shape = new BoxShape3D() }); if (i > 0) b.AddToGroup("Boss"); AddChild(b); }
        await ToSignal(GetTree(), "physics_frame"); await ToSignal(GetTree(), "physics_frame");
        Is("范围 + 分组返回全部", AreaManager.SphereDetect(Vector3.Zero, 20, "Enemy", "tags", "Boss").Count, 2); Is("RaycastAll", RayManager.RaycastAll(new(-5, 0, 0), Vector3.Right, 50).Count, 3);
        Is("RaycastWithTag", RayManager.RaycastWithTag(new(-5, 0, 0), Vector3.Right, 50, "Boss") is { } hit && Mathf.IsEqualApprox(hit.Distance, 7.5f, 0.01f), true);
        // 控制台、场景切换、线条
        HowConsole.Execute("timescale 1"); Is("控制台", HowConsole.Lines.Count > 0, true);
        var line = LineManager.DrawLine(new LineData("l", Colors.Red, Colors.Blue, Time: 0.1f), new(0, 0), new(9, 9)); Is("画线", line.GetPointCount(), 2); await Sec(0.3); Is("线条回收", line.GetParent() == null, true); line.Free();
        // 音频
        AudioManager.ChangeMusicVolume(0.5f); Is("总线", Math.Round(AudioServer.GetBusVolumeLinear(AudioServer.GetBusIndex("Music")), 2), 0.5);
        var wav = new AudioStreamWav { Data = new byte[44100], MixRate = 22050 }; AudioManager.AddMusic("m", wav, 1f); Is("音乐播放", AudioManager.IsMusicPlaying("m"), true); AudioManager.EndMusic("m", 0.1f); Is("音乐停止", AudioManager.IsMusicPlaying("m"), false);
    }
    async Task Press(Key k) { foreach (bool d in new[] { true, false }) { Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = k, Pressed = d }); await Sec(0.05); } }
    IEnumerator Forever(Action a) { while (true) { a(); yield return null; } }
    IEnumerator Inner(List<string> l) { l.Add("in1"); yield return new WaitForSeconds(0.05); l.Add("in2"); }
    IEnumerator Outer(List<string> l)
    {
        l.Add("1"); yield return Inner(l); l.Add("2"); yield return Task.Delay(30); l.Add("task"); double t = Time.GetTicksMsec(); yield return new WaitUntil(() => Time.GetTicksMsec() - t > 50);
        l.Add("until"); yield return this.StartCoroutine(Inner(new())); l.Add("3");
    }
}
