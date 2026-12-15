using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private static readonly string[] EffectNames = { "出现", "淡入", "飞入", "擦入", "移动", "缩放", "旋转", "闪烁", "抖动", "自定义路径", "消失", "淡出", "飞出", "擦出", "颜色" };
        private static readonly string[] TriggerNames = { "单击时", "与上一项同时", "上一项结束后" };
        private static readonly string[] TypeNames = { "文字", "矩形", "椭圆", "图片", "表格", "直线", "箭头", "音频", "视频", "附件", "网页", "形状", "树形导图" };
        private bool _updatingInspector;
        private BoardAnimation _selectedAnimation;
        private string _animationSelectionId;
        private string _animationPageId;
        private Point _animationDragStart;
        private int _animationDragIndex = -1;
        private const string AnimationDragFormat = "Whiteboard.AnimationIndex";

        private void InitializeAnimationInspector()
        {
            AnimationEffectCombo.ItemsSource = EffectNames;
            AnimationTriggerCombo.ItemsSource = TriggerNames;
            PageTransitionCombo.ItemsSource = new[] { "无过渡", "淡入", "推进", "擦除" };
            InteractionActionCombo.ItemsSource = new[] { "无操作", "显示对象", "隐藏对象", "切换显隐", "跳转到页面", "返回上一处", "播放音频片段", "生成教具副本" };
        }

        private void InspectorTab_Click(object sender, RoutedEventArgs e)
        {
            EndCanvasTextEdit();
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();
            ShowInspector((Button)sender);
        }

        private void ShowInspector(Button tab)
        {
            foreach (var button in new[] { PropertiesTab, AnimationsTab, InteractionsTab })
            {
                button.Background = button == tab ? (Brush)FindResource("AccentSoftBrush") : Brushes.Transparent;
                button.Foreground = (Brush)FindResource(button == tab ? "AccentBrush" : "SecondaryTextBrush");
            }
            PropertyInspector.Visibility = tab == PropertiesTab ? Visibility.Visible : Visibility.Collapsed;
            AnimationInspector.Visibility = tab == AnimationsTab ? Visibility.Visible : Visibility.Collapsed;
            InteractionInspector.Visibility = tab == InteractionsTab ? Visibility.Visible : Visibility.Collapsed;
            RefreshAnimationInspector();
        }

        private static string TargetLabel(BoardElement element, int index)
        {
            string text = element.Type == BoardElementType.Text || element.IsMedia || element.IsExternalResource ? (element.Content ?? "").Replace('\n', ' ').Trim() : "";
            if (element.MindMap != null) text = element.MindMap.Root.Text;
            if (text.Length > 10) text = text.Substring(0, 10) + "…";
            return (index + 1) + ". " + (element.Vector == null ? TypeNames[(int)element.Type] : VectorNames[(int)element.Vector.Kind]) + (text.Length == 0 ? "" : " · " + text);
        }

        private static void SetTargets(ComboBox combo, IEnumerable<KeyValuePair<string, string>> targets, string id)
        {
            combo.DisplayMemberPath = "Value";
            combo.SelectedValuePath = "Key";
            combo.ItemsSource = targets.ToList();
            combo.SelectedValue = id;
        }

        private BoardElement SingleTarget => _selectedElementIds.Count == 1 ? FindElement(_selectedElementId) : null;

        private void RefreshAnimationInspector()
        {
            if (_document == null || _isTeachingMode || _updatingInspector) return;
            var page = ActivePage;
            bool hasLinks = page.Elements.Any(e => e.Interaction != null);
            if (!hasLinks && page.Animations.Count == 0 && PropertyInspector.Visibility == Visibility.Visible)
            {
                RepairInteractionButton.Visibility = Visibility.Collapsed;
                return;
            }
            _updatingInspector = true;
            try
            {
                var names = page.Elements.Select((e, i) => new { e.Id, Label = TargetLabel(e, i) })
                    .ToDictionary(item => item.Id, item => item.Label);
                var pages = new HashSet<string>(_document.Pages.Select(p => p.Id));
                var invalid = page.Elements.FirstOrDefault(e => e.Interaction?.NeedsTarget == true &&
                    (e.Interaction.Action == InteractionAction.GoToPage ? !pages.Contains(e.Interaction.TargetId) : !names.ContainsKey(e.Interaction.TargetId)));
                var missing = page.Animations.FirstOrDefault(a => !names.ContainsKey(a.TargetId));
                RepairInteractionButton.Visibility = invalid != null || missing != null ? Visibility.Visible : Visibility.Collapsed;
                RepairInteractionButton.Tag = (object)invalid ?? missing;
                RepairInteractionButton.Content = invalid != null ? "关联目标已删除 · 修复" : "动画目标已删除 · 修复";
                if (PropertyInspector.Visibility == Visibility.Visible) return;
                BoardElement target = SingleTarget;
                string label = target == null ? "请选择画布中的一个对象" : names[target.Id];
                if (InteractionInspector.Visibility == Visibility.Visible)
                {
                    InteractionSelectionLabel.Text = label;
                    InteractionCard.IsEnabled = target != null;
                    InitiallyHiddenCheck.IsChecked = target?.InitiallyHidden == true;
                    InteractionActionCombo.SelectedIndex = target?.Interaction == null ? 0 : (int)target.Interaction.Action + 1;
                    PopulateInteractionTargets(target?.Interaction?.TargetId);
                    return;
                }
                if (page.Id != _animationPageId || target?.Id != _animationSelectionId || !page.Animations.Contains(_selectedAnimation))
                    _selectedAnimation = page.Animations.FirstOrDefault(a => a.TargetId == target?.Id);
                _animationPageId = page.Id;
                _animationSelectionId = target?.Id;
                AnimationSelectionLabel.Text = target == null ? "当前页面 · " + page.Title : label;
                PageTransitionCard.Visibility = target == null ? Visibility.Visible : Visibility.Collapsed;
                PageTransitionCombo.SelectedIndex = (int)page.Transition;
                AnimationSteps.ItemsSource = page.Animations.Select((step, i) =>
                {
                    string name = names.TryGetValue(step.TargetId, out string value) ? value : "目标已删除";
                    return (i + 1) + "  " + EffectNames[(int)step.Effect] + " · " + name;
                }).ToList();
                AnimationSteps.SelectedIndex = page.Animations.IndexOf(_selectedAnimation);
                AnimationEmptyHint.Visibility = page.Animations.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                SetTargets(AnimationTarget, names, _selectedAnimation?.TargetId ?? target?.Id);
                PopulateAnimationFields();
            }
            finally { _updatingInspector = false; }
        }

        private void RepairInteraction_Click(object sender, RoutedEventArgs e)
        {
            if (RepairInteractionButton.Tag is BoardElement source)
            {
                SelectOnly(source.Id);
                UpdateSelectionPanel();
                UpdateElementSelectionVisuals();
                ShowInspector(InteractionsTab);
            }
            else if (RepairInteractionButton.Tag is BoardAnimation step)
            {
                ShowInspector(AnimationsTab);
                AnimationSteps.SelectedIndex = ActivePage.Animations.IndexOf(step);
            }
        }

        private void PageTransition_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_updatingInspector || _isTeachingMode || _document == null || PageTransitionCombo.SelectedIndex < 0) return;
            BoardPage page = ActivePage;
            BoardTransition before = page.Transition, after = (BoardTransition)PageTransitionCombo.SelectedIndex;
            if (before != after) _history.Execute(new UndoableCommand("设置页面过渡", () => page.Transition = after, () => page.Transition = before));
        }

        private void PopulateAnimationFields()
        {
            int index = AnimationSteps.SelectedIndex;
            var step = _selectedAnimation ?? new BoardAnimation();
            AnimationEditorTitle.Text = index < 0 ? "新增动画" : "编辑第 " + (index + 1) + " 项";
            AnimationEffectCombo.SelectedIndex = (int)step.Effect;
            AnimationTriggerCombo.SelectedIndex = (int)step.Trigger;
            AnimationDuration.Text = (step.DurationMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);
            AnimationDelay.Text = (step.DelayMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);
            SetAnimationParameter(step);
            MoveAnimationUp.IsEnabled = index > 0;
            MoveAnimationDown.IsEnabled = index >= 0 && index + 1 < ActivePage.Animations.Count;
            RemoveAnimation.IsEnabled = ApplyAnimation.IsEnabled = index >= 0;
            PreviewAnimationPage.IsEnabled = ActivePage.Animations.Count > 0;
            PreviewAnimationStep.IsEnabled = AddAnimation.IsEnabled = ActivePage.Elements.Count > 0;
            AnimationError.Text = index >= 0 && AnimationTarget.SelectedIndex < 0 ? "请选择新的目标，或删除这项动画。" : "";
            if (index >= 0) AnimationSteps.ScrollIntoView(AnimationSteps.SelectedItem);
        }

        private void AnimationStep_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_updatingInspector || _isTeachingMode || AnimationSteps.SelectedIndex < 0) return;
            _selectedAnimation = ActivePage.Animations[AnimationSteps.SelectedIndex];
            AnimationTarget.SelectedValue = _selectedAnimation.TargetId;
            PopulateAnimationFields();
        }

        private void AnimationEffect_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_updatingInspector || AnimationEffectCombo.SelectedIndex < 0) return;
            var effect = (AnimationEffect)AnimationEffectCombo.SelectedIndex;
            SetAnimationParameter(_selectedAnimation?.Effect == effect ? _selectedAnimation : new BoardAnimation { Effect = effect });
        }

        private void SetAnimationParameter(BoardAnimation step)
        {
            string label = null, value = "";
            switch (step.Effect)
            {
                case AnimationEffect.Move:
                    label = "相对位移 X,Y";
                    value = FormattableString.Invariant($"{step.OffsetX},{step.OffsetY}");
                    break;
                case AnimationEffect.Rotate:
                    label = "旋转角度（度）";
                    value = step.Degrees.ToString(CultureInfo.InvariantCulture);
                    break;
                case AnimationEffect.Scale:
                    label = "缩放倍数";
                    value = step.Scale.ToString(CultureInfo.InvariantCulture);
                    break;
                case AnimationEffect.Path:
                    label = "相对坐标 X,Y（空格分隔）";
                    value = step.Path == null ? "0,0 80,-60 160,0" : string.Join(" ", step.Path.Select(p => FormattableString.Invariant($"{p.X},{p.Y}")));
                    break;
                case AnimationEffect.Color:
                    label = "起始颜色,结束颜色";
                    value = (step.ColorFrom ?? "#FFFFFFFF") + "," + (step.ColorTo ?? "#FF202733");
                    break;
            }
            AnimationParameters.Visibility = label == null ? Visibility.Collapsed : Visibility.Visible;
            AnimationParameterLabel.Text = label;
            AnimationParameterText.Text = value;
        }

        private static double AnimationNumber(string text)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
                double.IsInfinity(value) || double.IsNaN(value)) throw new FormatException("请输入有效数字，小数点使用 .");
            return value;
        }

        private static int AnimationTime(string text)
        {
            double seconds = AnimationNumber(text);
            if (seconds < 0 || seconds > 60) throw new FormatException("时长和延迟范围为 0 至 60 秒。");
            return (int)Math.Round(seconds * 1000);
        }

        private static MotionPoint ReadMotionPoint(string text)
        {
            var pair = text.Split(',', '，');
            if (pair.Length != 2) throw new FormatException("每个坐标需要两个数字，例如 100,50。");
            return new MotionPoint { X = AnimationNumber(pair[0]), Y = AnimationNumber(pair[1]) };
        }

        private BoardAnimation ReadAnimation()
        {
            var step = new BoardAnimation
            {
                TargetId = AnimationTarget.SelectedValue as string,
                Effect = (AnimationEffect)AnimationEffectCombo.SelectedIndex,
                Trigger = (AnimationTrigger)AnimationTriggerCombo.SelectedIndex,
                DurationMs = AnimationTime(AnimationDuration.Text), DelayMs = AnimationTime(AnimationDelay.Text)
            };
            if (step.TargetId == null) throw new FormatException("请选择要播放动画的对象。");
            string parameter = AnimationParameterText.Text;
            switch (step.Effect)
            {
                case AnimationEffect.Move:
                    MotionPoint offset = ReadMotionPoint(parameter);
                    step.OffsetX = offset.X;
                    step.OffsetY = offset.Y;
                    break;
                case AnimationEffect.Rotate: step.Degrees = AnimationNumber(parameter); break;
                case AnimationEffect.Scale: step.Scale = AnimationNumber(parameter); break;
                case AnimationEffect.Path:
                    step.Path = parameter.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(ReadMotionPoint).ToList();
                    break;
                case AnimationEffect.Color:
                    string[] colors = parameter.Split(',', '，');
                    if (colors.Length != 2) throw new FormatException("颜色动画需要两个颜色，例如 #FFFFFFFF,#FF202733。");
                    step.ColorFrom = colors[0].Trim();
                    step.ColorTo = colors[1].Trim();
                    break;
            }
            step.Validate();
            return step;
        }

        private void SaveAnimation_Click(object sender, RoutedEventArgs e)
        {
            BoardAnimation step;
            try { step = ReadAnimation(); }
            catch (Exception error) when (error is FormatException || error is InvalidOperationException || error is OverflowException)
            {
                AnimationError.Text = error.Message;
                return;
            }
            var steps = ActivePage.Animations.ToList();
            if (sender == ApplyAnimation && AnimationSteps.SelectedIndex >= 0) steps[AnimationSteps.SelectedIndex] = step;
            else steps.Add(step);
            ReplaceAnimationSteps(steps, step, sender == ApplyAnimation ? "更新动画" : "新增动画");
        }

        private void ReplaceAnimationSteps(List<BoardAnimation> next, BoardAnimation selection, string name)
        {
            var page = ActivePage;
            var old = page.Animations;
            var before = _selectedAnimation;
            _history.Execute(new UndoableCommand(name,
                () => { page.Animations = next; _selectedAnimation = selection; },
                () => { page.Animations = old; _selectedAnimation = before; }));
        }

        private void RemoveAnimation_Click(object sender, RoutedEventArgs e)
        {
            var steps = ActivePage.Animations.ToList();
            int index = AnimationSteps.SelectedIndex;
            if (index < 0) return;
            steps.RemoveAt(index);
            ReplaceAnimationSteps(steps, steps.Count == 0 ? null : steps[Math.Min(index, steps.Count - 1)], "删除动画");
        }

        private void MoveAnimation_Click(object sender, RoutedEventArgs e)
        {
            int from = AnimationSteps.SelectedIndex;
            MoveAnimationStep(from, from + (sender == MoveAnimationUp ? -1 : 1));
        }

        private void MoveAnimationStep(int from, int to)
        {
            var steps = ActivePage.Animations.ToList();
            if (from < 0 || from >= steps.Count || to < 0 || to >= steps.Count || from == to) return;
            BoardAnimation step = steps[from];
            steps.RemoveAt(from);
            steps.Insert(to, step);
            ReplaceAnimationSteps(steps, step, "调整动画顺序");
        }

        private int AnimationIndexAt(DependencyObject source)
        {
            var row = ItemsControl.ContainerFromElement(AnimationSteps, source);
            return row == null ? -1 : AnimationSteps.ItemContainerGenerator.IndexFromContainer(row);
        }

        private void AnimationSteps_MouseDown(object sender, MouseButtonEventArgs e)
        {
            _animationDragIndex = AnimationIndexAt(e.OriginalSource as DependencyObject);
            _animationDragStart = e.GetPosition(AnimationSteps);
        }

        private void AnimationSteps_MouseMove(object sender, MouseEventArgs e)
        {
            if (_animationDragIndex < 0 || e.LeftButton != MouseButtonState.Pressed) return;
            Vector delta = e.GetPosition(AnimationSteps) - _animationDragStart;
            if (Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance &&
                Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance) return;
            var data = new DataObject(AnimationDragFormat, _animationDragIndex);
            _animationDragIndex = -1;
            DragDrop.DoDragDrop(AnimationSteps, data, DragDropEffects.Move);
        }

        private void AnimationSteps_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(AnimationDragFormat) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        private void AnimationSteps_Drop(object sender, DragEventArgs e)
        {
            if (!(e.Data.GetData(AnimationDragFormat) is int from)) return;
            int to = AnimationIndexAt(e.OriginalSource as DependencyObject);
            MoveAnimationStep(from, to < 0 ? ActivePage.Animations.Count - 1 : to);
            e.Handled = true;
        }

        private void InteractionAction_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!_updatingInspector) PopulateInteractionTargets(null);
        }

        private void PopulateInteractionTargets(string id)
        {
            int index = InteractionActionCombo.SelectedIndex;
            bool pageAction = index == (int)InteractionAction.GoToPage + 1;
            bool needsTarget = index > 0 && new BoardInteraction { Action = (InteractionAction)(index - 1) }.NeedsTarget;
            CloneHint.Visibility = index == (int)InteractionAction.CloneSelf + 1 ? Visibility.Visible : Visibility.Collapsed;
            InteractionTargetRow.Visibility = needsTarget ? Visibility.Visible : Visibility.Collapsed;
            bool audio = index == (int)InteractionAction.PlayAudio + 1;
            InteractionTargetLabel.Text = pageAction ? "目标页面" : audio ? "本页音频" : "目标对象";
            var targets = pageAction
                ? _document.Pages.Select((p, i) => new KeyValuePair<string, string>(p.Id, (i + 1) + ". " + p.Title))
                : ActivePage.Elements.Select((el, i) => new { el, i }).Where(row => !audio || row.el.Type == BoardElementType.Audio)
                    .Select(row => new KeyValuePair<string, string>(row.el.Id, TargetLabel(row.el, row.i)));
            SetTargets(InteractionTarget, targets, id);
            InteractionError.Text = needsTarget && id != null && InteractionTarget.SelectedIndex < 0 ? "目标已删除，请重新选择。" : "";
        }

        private void ApplyInteraction_Click(object sender, RoutedEventArgs e)
        {
            var element = SingleTarget;
            if (element == null || _isTeachingMode) return;
            int index = InteractionActionCombo.SelectedIndex;
            var after = index <= 0 ? null : new BoardInteraction { Action = (InteractionAction)(index - 1) };
            if (after?.NeedsTarget == true)
            {
                after.TargetId = InteractionTarget.SelectedValue as string;
                if (after.TargetId == null) { InteractionError.Text = "请选择关联目标。"; return; }
            }
            var before = element.Interaction;
            bool oldHidden = element.InitiallyHidden, newHidden = InitiallyHiddenCheck.IsChecked == true;
            if (oldHidden == newHidden && before?.Action == after?.Action && before?.TargetId == after?.TargetId) return;
            _history.Execute(new UndoableCommand("设置对象关联",
                () => { element.Interaction = after; element.InitiallyHidden = newHidden; },
                () => { element.Interaction = before; element.InitiallyHidden = oldHidden; }));
        }
    }
}
