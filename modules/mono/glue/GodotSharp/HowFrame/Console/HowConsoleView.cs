using System.Linq;
using Godot;

namespace HowFrame
{
    /// <summary>控制台界面：` 或 F1 开关；Enter 执行，↑↓ 历史，Tab 补全，Esc 关闭。</summary>
    public partial class HowConsoleView : CanvasLayer
    {
        private const int TopLayer = 120;
        private static HowConsoleView _instance;

        private RichTextLabel _output;
        private LineEdit _input;
        private int _historyIndex = -1;
        private bool _wasPaused;

        /// <summary>打开控制台时是否暂停游戏</summary>
        public static bool PauseWhenOpen = false;

        public static bool IsOpen => IsInstanceValid(_instance) && _instance.Visible;

        internal static void Create()
        {
            if (IsInstanceValid(_instance)) return;
            _instance = new HowConsoleView { Name = "HowConsole", Layer = TopLayer, Visible = false };
            HowRoot.Instance.AddChild(_instance);
        }

        public static void Toggle()
        {
            Create();
            _instance.SetOpen(!_instance.Visible);
        }

        public override void _Ready()
        {
            var panel = new PanelContainer { AnchorRight = 1f, AnchorBottom = 0.5f };
            panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.05f, 0.05f, 0.07f, 0.93f),
                ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8,
            });
            AddChild(panel);

            var box = new VBoxContainer();
            panel.AddChild(box);
            _output = new RichTextLabel
            {
                ScrollFollowing = true, SelectionEnabled = true, FocusMode = Control.FocusModeEnum.None,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            };
            _output.AddThemeFontSizeOverride("normal_font_size", 14);
            box.AddChild(_output);
            _input = new LineEdit { PlaceholderText = "help", KeepEditingOnTextSubmit = true };
            _input.TextSubmitted += Submit;
            box.AddChild(_input);

            foreach (var line in HowConsole.Lines) Append(line);
            HowConsole.OnLine += Append;
        }

        public override void _ExitTree() => HowConsole.OnLine -= Append;

        public override void _Input(InputEvent e)
        {
            if (e is not InputEventKey { Pressed: true } key) return;
            var code = key.PhysicalKeycode;
            if (code is Key.Quoteleft or Key.F1)
            {
                if (!key.Echo) SetOpen(!Visible);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (!Visible) return;
            switch (code)
            {
                case Key.Escape: SetOpen(false); break;
                case Key.Up: BrowseHistory(-1); break;
                case Key.Down: BrowseHistory(1); break;
                case Key.Tab: AutoComplete(); break;
                default: return;
            }
            GetViewport().SetInputAsHandled();
        }

        private void SetOpen(bool open)
        {
            if (Visible == open) return;
            Visible = open;
            if (open) _input.GrabFocus();
            else _input.ReleaseFocus();
            if (!PauseWhenOpen) return;
            if (open) _wasPaused = GetTree().Paused;
            GetTree().Paused = open || _wasPaused;
        }

        private void Append(HowConsole.Line line)
        {
            if (_output.GetParagraphCount() > HowConsole.MaxLines) _output.RemoveParagraph(0);
            _output.PushColor(ColorOf(line.Type));
            _output.AddText(line.Text + "\n");
            _output.Pop();
        }

        private void Submit(string text)
        {
            _input.Clear();
            _historyIndex = -1;
            if (text.Trim() is not { Length: > 0 } command) return;
            HowConsole.Execute(command);
            if (HowConsole.Lines.Count == 0) _output.Clear(); // clear 命令
        }

        private void BrowseHistory(int delta)
        {
            var history = HowConsole.History;
            if (history.Count == 0) return;
            if (_historyIndex < 0) _historyIndex = history.Count;
            _historyIndex = Mathf.Clamp(_historyIndex + delta, 0, history.Count);
            SetText(_historyIndex < history.Count ? history[_historyIndex] : "");
        }

        private void AutoComplete()
        {
            string head = _input.Text.TrimStart();
            if (head.Contains(' ')) return;
            var matches = HowConsole.Complete(head).ToList();
            if (matches.Count == 0) return;
            if (matches.Count == 1)
            {
                SetText(matches[0] + " ");
                return;
            }
            // 补到公共前缀，并列出候选
            string common = matches.Aggregate((a, b) =>
            {
                int n = 0;
                while (n < a.Length && n < b.Length && char.ToLowerInvariant(a[n]) == char.ToLowerInvariant(b[n])) n++;
                return a[..n];
            });
            if (common.Length > head.Length) SetText(common);
            HowConsole.Print(string.Join("  ", matches));
        }

        private void SetText(string text)
        {
            _input.Text = text;
            _input.CaretColumn = text.Length;
        }

        private static Color ColorOf(HowConsole.LineType type) => type switch
        {
            HowConsole.LineType.Input => new Color(0.55f, 0.8f, 1f),
            HowConsole.LineType.Warning => new Color(1f, 0.85f, 0.4f),
            HowConsole.LineType.Error => new Color(1f, 0.45f, 0.45f),
            HowConsole.LineType.Log => new Color(0.75f, 0.75f, 0.75f),
            _ => Colors.White,
        };
    }
}
