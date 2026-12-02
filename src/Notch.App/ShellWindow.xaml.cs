using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Notch.App.ViewModels;
using System.ComponentModel;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
namespace Notch.App;

public partial class ShellWindow : Window
{
    internal static readonly DependencyProperty TransitionProgressProperty = DependencyProperty.Register(
        "TransitionProgress", typeof(double), typeof(ShellWindow),
        new PropertyMetadata(0d, (owner, args) => ((ShellWindow)owner).Controller?.RenderTransition((double)args.NewValue)));
    internal void SetViewport(double width, double height, double scale = 1)
    {
        Shell.Padding = new Thickness(8 * scale, 0, 8 * scale, 0);
        ShellContent.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);
        ShellContent.Width = Math.Max(0, width - 16);
        ShellContent.Height = height;
        ShellContent.HorizontalAlignment = HorizontalAlignment.Center;
        ShellContent.VerticalAlignment = VerticalAlignment.Top;
    }
    internal void SetProfile(double width, double height, double radius) => Shell.SetProfile(width, height, radius);
    internal double ContentOpacity { get => ShellContent.Opacity; set => ShellContent.Opacity = value; }
    // Capture the current blend once when retargeting. Reversals then start from
    // exactly what is on screen, even halfway between two different layouts.
    internal void CaptureOutgoingContent()
    {
        var width = ShellViewport.ActualWidth;
        var height = ShellViewport.ActualHeight;
        if (width <= 0 || height <= 0) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * dpi.DpiScaleX),
            (int)Math.Ceiling(height * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(ShellViewport);
        bitmap.Freeze();
        OutgoingContent.Source = bitmap;
        OutgoingContent.Width = width;
        OutgoingContent.Height = height;
        OutgoingContent.Opacity = 1;
        OutgoingContent.RenderTransform = Transform.Identity;
    }
    internal void BlendContent(double progress)
    {
        var reveal = Math.Clamp((progress - .08) / .82, 0, 1);
        ContentOpacity = reveal * reveal * (3 - 2 * reveal);
        OutgoingContent.Opacity = Math.Pow(1 - progress, 3);
        ShellContent.RenderTransform = new ScaleTransform(.96 + .04 * progress, .92 + .08 * progress);
    }
    internal void FinishContentTransition()
    {
        ContentOpacity = 1;
        ShellContent.RenderTransform = Transform.Identity;
        OutgoingContent.Opacity = 0;
        OutgoingContent.Source = null;
    }
    internal void SetNotification(IslandNotification? notification)
    {
        if (notification is null) return;
        NotificationView.Height = notification.Height;
        NotificationTitle.Text = notification.Title;
        NotificationDetail.Text = notification.Detail;
        var color = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : notification.Kind == NotificationKind.Allowance
            ? notification.Critical ? Brushes.Salmon : Brushes.Tan
            : notification.Kind == NotificationKind.Input ? Brushes.Tan : (Brush)FindResource("Accent");
        NotificationGlyph.Text = notification.Kind == NotificationKind.Ready ? "✓" : "!";
        NotificationGlyph.Foreground = color;
        NotificationTitle.Foreground = color;
        NotificationProgress.Foreground = color;
        NotificationProgress.Value = notification.RemainingPercent ?? 0;
        NotificationProgress.Visibility = notification.RemainingPercent.HasValue ? Visibility.Visible : Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetName(NotificationView, notification.Title + ". " + notification.Detail);
    }
    public ShellController? Controller { get; set; }
    public bool IsMenuOpen { get; private set; }
    public bool HasLoginPopup => MusicBrowser.HasLoginPopup;
    internal object BrowserDiagnostics => MusicBrowser.Diagnostics;
    public ShellWindow()
    {
        InitializeComponent();
        CompactView.MouseLeftButtonUp += (_, _) => Controller?.Expand();
        // Preview buttons route their own actions. No background click handler can swallow them.
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) { old.FocusRequested -= FocusEditor; old.PropertyChanged -= ViewChanged; old.CompletionAnimationRequested -= PlayCompletionAnimation; }
            if (e.NewValue is MainViewModel current) { current.FocusRequested += FocusEditor; current.PropertyChanged += ViewChanged; current.CompletionAnimationRequested += PlayCompletionAnimation; }
        };
        MusicBrowser.ShortcutPressed += (key, modifiers) => Controller?.BrowserShortcut(key, modifiers);
        CollapseButton.Click += async (_, _) => { if (Controller is not null) await Controller.Collapse(); };
        NotificationOpenButton.Click += (_, _) => Controller?.ExpandCodex();
        NotificationDismissButton.Click += (_, _) => Controller?.DismissNotification();
    }
    private string? lastPillText;
    private string? pendingFocus;
    private bool transitioning;
    private void ViewChanged(object? sender, PropertyChangedEventArgs e)
    {
        if(DataContext is not MainViewModel vm) return;
        if(e.PropertyName is nameof(vm.SelectedTab) or nameof(vm.IsEditingNote) or nameof(vm.IsEditingTask) or nameof(vm.IsEditingSnippet))
        {
            // Avoid revealing a browser while its asynchronous navigation is still updating.
            if(vm.Expanded && !(vm.SelectedTab==2 && vm.MusicSection==1)) Motion.Reveal(PageHost);
        }
        if(e.PropertyName==nameof(vm.Pill) && lastPillText!=vm.Pill.Text)
        {
            lastPillText=vm.Pill.Text;
            if(vm.Pill.IsWorking && Motion.Allowed && CompactView.IsVisible)
                ActivityDot.BeginAnimation(OpacityProperty,new DoubleAnimation(.35,1,TimeSpan.FromMilliseconds(450)) { AutoReverse=true,FillBehavior=FillBehavior.Stop });
        }
    }
    public void PlayCompletionAnimation()
    {
        if(!IsVisible) return;
        var opacity=new DoubleAnimationUsingKeyFrames { FillBehavior=FillBehavior.Stop };
        opacity.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.Zero)));
        opacity.KeyFrames.Add(new LinearDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Motion.Allowed?100:0))));
        opacity.KeyFrames.Add(new DiscreteDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(850))));
        opacity.KeyFrames.Add(new LinearDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Motion.Allowed?1150:850))));
        CompletionMark.BeginAnimation(OpacityProperty,opacity);
        if(!Motion.Allowed) return;
        var pop=new DoubleAnimationUsingKeyFrames { FillBehavior=FillBehavior.Stop };
        pop.KeyFrames.Add(new DiscreteDoubleKeyFrame(.9,KeyTime.FromTimeSpan(TimeSpan.Zero)));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160)),new CubicEase { EasingMode=EasingMode.EaseOut }));
        var scale=(ScaleTransform)CompletionMark.RenderTransform;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,pop);scale.BeginAnimation(ScaleTransform.ScaleYProperty,pop);
    }
    private void FocusEditor(string target)
    {
        pendingFocus=target;
        Dispatcher.BeginInvoke(TryFocusEditor,DispatcherPriority.Input);
    }
    private void TryFocusEditor()
    {
        if (transitioning || pendingFocus is null) return;
        if (DataContext is not MainViewModel { Expanded: true }) { pendingFocus=null; return; }
        var field = pendingFocus switch { "task" => TaskInput, "taskBody" => TaskBody, "note" => NoteTitle, "snippet" => SnippetTitle, "noteSearch" => NoteSearchField, "snippetSearch" => SnippetSearchField, _ => null };
        if (field is null || !field.IsVisible) { pendingFocus=null; return; }
        field.Focus();
        if (pendingFocus is not ("task" or "taskBody")) field.SelectAll();
        pendingFocus=null;
    }
    private void OpenMenu(Button owner, params MenuItem[] entries) => OpenMenu(owner, false, entries);
    private void OpenMenu(Button owner, bool noActivate, params MenuItem[] entries)
    {
        var menu = new ContextMenu { PlacementTarget = owner, Placement = PlacementMode.Bottom, Focusable = !noActivate };
        foreach (var item in entries) { if (noActivate) item.Focusable = false; menu.Items.Add(item); }
        if (noActivate) menu.Opened += (_, _) =>
        {
            if (PresentationSource.FromVisual(menu) is System.Windows.Interop.HwndSource popup)
                Notch.Infrastructure.Windows.NativeWindow.SetNoActivate(popup.Handle, true);
        };
        IsMenuOpen = true;
        menu.Closed += (_, _) => IsMenuOpen = false;
        owner.ContextMenu = menu; menu.IsOpen = true;
    }
    private static MenuItem ActionItem(string label, System.Windows.Input.ICommand command, object? parameter = null)
        => new() { Header = label, Command = command, CommandParameter = parameter };
    private void NoteMenuClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) OpenMenu((Button)sender,
            ActionItem("Delete note…", vm.DeleteNoteCommand), ActionItem("Open Sticky Notes ↗", vm.StickyNotesCommand));
    }
    private void SnippetMenuClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) OpenMenu((Button)sender,
            ActionItem("Replace with clipboard", vm.PasteSnippetCommand), ActionItem("Delete snippet…", vm.DeleteSnippetCommand));
    }
    private void TaskMenuClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || ((Button)sender).DataContext is not TaskEditor task) return;
        var index = Array.IndexOf(vm.VisibleTasks,task);
        var up = ActionItem("Move up",vm.MoveTaskUpCommand,task); up.IsEnabled = !task.Completed && index > 0;
        var down = ActionItem("Move down",vm.MoveTaskDownCommand,task); down.IsEnabled = !task.Completed && index >= 0 && index < vm.VisibleTasks.Length-1;
        OpenMenu((Button)sender,ActionItem("Open full task",vm.OpenTaskCommand,task),up,down,ActionItem("Delete task",vm.DeleteTaskCommand,task));
    }
    private void TaskTextOverflowChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox field || field.Parent is not Grid row) return;
        var open = row.Children.OfType<Button>().FirstOrDefault(button => button.Name == "OpenTaskButton");
        if (open is null) return;
        // Keep the button's space reserved so showing it cannot change the overflow threshold.
        open.Visibility = field.ExtentWidth > field.ViewportWidth + .5 || field.Text.IndexOfAny(['\r', '\n']) >= 0
            ? Visibility.Visible : Visibility.Hidden;
    }
    public void SetTransitioning(bool value)
    {
        transitioning=value;
        MusicBrowser.SetTransitioning(value);
        if (!value) Dispatcher.BeginInvoke(TryFocusEditor,DispatcherPriority.Input);
    }
    public void DisposeBrowsers() => MusicBrowser.Dispose();
    public bool DismissDropdown() => CloseDropdown(this);
    private static bool CloseDropdown(DependencyObject root)
    {
        if (root is ComboBox { IsDropDownOpen: true } combo) { combo.IsDropDownOpen = false; return true; }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (CloseDropdown(VisualTreeHelper.GetChild(root, i))) return true;
        return false;
    }
    public void ShowState(bool expanded, bool preview, bool notification = false)
    {
        CompactView.Visibility = expanded || preview || notification ? Visibility.Collapsed : Visibility.Visible;
        PreviewView.Visibility = preview && !notification ? Visibility.Visible : Visibility.Collapsed;
        ExpandedView.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        NotificationView.Visibility = notification ? Visibility.Visible : Visibility.Collapsed;
        NotificationView.VerticalAlignment = expanded ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        NotificationView.Margin = expanded ? new Thickness(12, 0, 12, 28) : new Thickness(0);
        if (Controller is null) Shell.BottomRadius = expanded ? 18 : 11;
    }
}
