// 由 HowFrame 编辑器工具生成，请勿手动修改（项目 > 工具 > HowFrame > 生成代码）
// 场景: res://GameRes/UI/TestPanel.tscn
// 在场景里给节点勾选“作为唯一名称访问”(%)，就会出现在这里
using Godot;

partial class TestPanel
{
    private Label Hello;
    private Button Go;
    private GpuParticles2D Fx;

    protected override void BindView()
    {
        Hello = GetNode<Label>("%Hello");
        Go = GetNode<Button>("%Go");
        Go.Pressed += () => OnGoPressed();
        Fx = GetNode<GpuParticles2D>("%Fx");
    }

    partial void OnGoPressed();
}
