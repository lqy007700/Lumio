using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Lumio;

internal partial class PanelWindow
{
    private static readonly string[] Icons =
    [
        "M3 6 H21 Q23 6 23 8 V19 Q23 21 21 21 H3 Q1 21 1 19 V8 Q1 6 3 6 M8 6V3H16V6 M1 12Q12 16 23 12 M12 12V15",
        "M8 5H16Q21 5 22 12L23 18Q22 22 18 18L16 16H8L6 18Q2 22 1 18L2 12Q3 5 8 5 M6 11H10M8 9V13M15 12H15.4M18 10H18.4",
        "M5 3H19Q23 3 23 7V17Q23 21 19 21H5Q1 21 1 17V7Q1 3 5 3 M10 8L16 12L10 16Z",
        "M21 14A9 9 0 0 1 10 3A9 9 0 1 0 21 14Z"
    ];
    private static readonly string[] IconNames = ["公文包", "手柄", "播放", "月亮"];
    private int _editing, _icon, _minutes;
    private bool _fromManager;
    private int? _marked;

    private static Path SceneIcon(int icon) => new()
    {
        Data = Geometry.Parse(Icons[icon]), Stretch = Stretch.Uniform, Width = 17, Height = 17,
        StrokeThickness = 1.7, StrokeLineJoin = PenLineJoin.Round,
        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
    };

    private void BuildScenes()
    {
        SceneStrip.Children.Clear();
        foreach (var (index, scene) in Prefs.Scenes.Index())
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(SceneIcon(scene.Icon));
            row.Children.Add(new TextBlock { Text = scene.Name, FontSize = scene.Name.Length > 3 ? 12 : 13,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5,0,0,0) });
            var button = new Button { Content = row, Padding = new Thickness(1) };
            AutomationProperties.SetName(button, scene.Name);
            ToolTipService.SetInitialShowDelay(button, 350);
            button.Click += (_, _) => _vm.ApplyScene(index, SystemParameters.ClientAreaAnimation);
            button.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; EditScene(index, false); };
            button.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Apps || e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift)
                { e.Handled = true; EditScene(index, false); }
            };
            SceneStrip.Children.Add(button);
        }
        MarkScene();
    }

    private void MarkScene()
    {
        var active = _vm.ActiveScene;
        if (_marked != active)
        {
            SceneMarker.Visibility = active.HasValue ? Visibility.Visible : Visibility.Hidden;
            if (active.HasValue)
            {
                double x = active.Value * SceneMarker.Width, from = MarkerOffset.X;
                MarkerOffset.BeginAnimation(TranslateTransform.XProperty, null);
                MarkerOffset.X = x;
                if (_marked.HasValue && SystemParameters.ClientAreaAnimation)
                    MarkerOffset.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, x,
                        TimeSpan.FromMilliseconds(190)) { DecelerationRatio = .85, FillBehavior = FillBehavior.Stop });
            }
            _marked = active;
        }
        for (int i = 0; i < SceneStrip.Children.Count; i++)
        {
            var button = (Button)SceneStrip.Children[i];
            var icon = (Path)((StackPanel)button.Content).Children[0];
            button.SetResourceReference(ForegroundProperty, i == active ? "Ink" : "Muted");
            icon.SetResourceReference(Shape.StrokeProperty, i == active ? "AccentInk" : "Muted");
            button.FontWeight = i == active ? FontWeights.SemiBold : FontWeights.Normal;
            if (i != active)
            {
                AutomationProperties.SetItemStatus(button, "");
                button.ToolTip = Prefs.Scenes[i].Summary + "\n右键编辑场景";
            }
        }
        UpdateModified();
    }

    private void UpdateModified()
    {
        bool modified = _vm.SceneModified;
        ModifiedDot.Visibility = modified ? Visibility.Visible : Visibility.Hidden;
        if (_vm.ActiveScene is int i)
        {
            var button = (Button)SceneStrip.Children[i];
            AutomationProperties.SetItemStatus(button, modified ? "已微调" : "当前场景");
            button.ToolTip = Prefs.Scenes[i].Summary + (modified ? "\n已微调，单击恢复预设" : "") + "\n右键编辑场景";
        }
    }

    private void ManageScenesClick(object sender, RoutedEventArgs e)
    {
        BuildSceneList();
        ShowDialogPanel(SceneManager, "管理场景");
    }
    private void BuildSceneList()
    {
        SceneList.Children.Clear();
        foreach (var (i, scene) in Prefs.Scenes.Index())
        {
            var row = new DockPanel { Height = 48 };
            void MoveButton(int step, string text)
            {
                int dest = i + step;
                var move = new Button { Width = 36, Content = text, FontSize = 18, IsEnabled = dest >= 0 && dest < Prefs.Scenes.Length };
                AutomationProperties.SetName(move, (step < 0 ? "上移" : "下移") + scene.Name);
                move.Click += (_, _) =>
                {
                    _vm.SwapScenes(i, dest);
                    BuildScenes(); BuildSceneList();
                };
                DockPanel.SetDock(move, Dock.Right); row.Children.Add(move);
            }
            MoveButton(1, "↓"); MoveButton(-1, "↑");
            var edit = new Button { Content = scene.Name + "   ·   " + scene.Brightness + "%", Margin = new Thickness(0,4,8,4) };
            edit.SetResourceReference(BackgroundProperty, "Soft");
            edit.Click += (_, _) => EditScene(i, true);
            row.Children.Add(edit); SceneList.Children.Add(row);
        }
    }

    private void EditScene(int i, bool fromManager)
    {
        _editing = i; _fromManager = fromManager;
        var scene = Prefs.Scenes[i];
        SceneName.Text = scene.Name; _icon = scene.Icon;
        SceneLevel.Value = scene.Brightness; SceneWarmth.Value = scene.Warmth;
        SceneEye.IsChecked = scene.Eye; SceneAwake.IsChecked = scene.Awake; _minutes = scene.Minutes;
        EditorHint.Text = "保存后，下次点击该场景时生效";
        EditOptions(); ShowDialogPanel(SceneEditor, "编辑场景");
    }
    private void EditOptions()
    {
        IconChoices.Children.Clear(); SceneTimes.Children.Clear();
        foreach (var (index, name) in IconNames.Index())
        {
            var icon = SceneIcon(index);
            icon.SetResourceReference(Shape.StrokeProperty, index == _icon ? "AccentInk" : "Muted");
            var button = new Button { Content = icon, ToolTip = name, Padding = new Thickness(0) };
            AutomationProperties.SetName(button, name);
            if (index == _icon) button.SetResourceReference(BackgroundProperty, "Soft");
            button.Click += (_, _) => { _icon = index; EditOptions(); };
            IconChoices.Children.Add(button);
        }
        foreach (int minutes in new[] { 15, 30, 60, 120, 0 })
            Option(SceneTimes, minutes == 0 ? "持续" : $"{minutes} 分", minutes == _minutes, () => { _minutes = minutes; EditOptions(); });
    }
    private void CancelScene(object sender, RoutedEventArgs e)
    {
        if (_fromManager) ManageScenesClick(sender, e);
        else CloseOverlay();
    }
    private void SaveSceneClick(object sender, RoutedEventArgs e)
    {
        var name = SceneName.Text.Trim();
        if (!Scene.ValidName(name)) { EditorHint.Text = "请输入 1 至 4 个字的场景名称"; SceneName.Focus(); return; }
        Prefs.Scenes[_editing] = new Scene(name, _icon, (int)SceneLevel.Value, SceneEye.IsChecked == true,
            (int)SceneWarmth.Value, SceneAwake.IsChecked == true, _minutes);
        _vm.SaveLater(); BuildScenes(); CancelScene(sender, e);
    }
}
