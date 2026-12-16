using HowFrame;
public partial class TestPanel : PanelBase
{
    public string Text => Hello.Text; public int Clicks, Shows; public object Param;
    protected override void Init() { }
    protected override void WhenShow() => Shows++;
    protected override void WhenShowWithParameter(object p) => Param = p;
    partial void OnGoPressed() => Clicks++;
    public void ClickGo() => Go.EmitSignal("pressed");
}
