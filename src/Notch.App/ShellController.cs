using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Notch.App.ViewModels;
using Notch.Core;
using Notch.Infrastructure.Windows;
using Forms = System.Windows.Forms;

namespace Notch.App;

public sealed class ShellController : IDisposable
{
    private const double PreviewWidth = 320;
    private readonly ShellWindow window;
    private readonly MainViewModel vm;
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer hover = new() { Interval = TimeSpan.FromMilliseconds(35) };
    private readonly DispatcherTimer displayRefresh = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly DispatcherTimer notificationExpiry = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly List<IslandNotification> pendingNotifications = [];
    private IslandNotification? notification;
    private long notificationStarted;
    private readonly Func<Point?> pointerPosition;
    private long? hoverStarted, leaveStarted;
    private readonly nint hwnd;
    private readonly HwndSource source;
    private readonly Forms.NotifyIcon tray;
    private SettingsWindow? settings;
    private bool hidden, locked, fullscreen, preview, closing, waitForPointerExit;
    private double targetWidth = double.NaN, targetHeight = double.NaN;
    private double targetContentScale = 1;
    private (string Name, int X, int Y, int Width, int Height, uint Dpi)? displayStamp;
    private int resizeVersion;
    private bool configuringTransition;
    private double fromWidth, fromHeight, fromRadius = 11, targetRadius = 11;
    private (bool Expanded, bool Preview, IslandNotification? Notification) targetState;
    private double visibleRadius = 11;
    internal double VisibleWidth { get; private set; }
    internal double VisibleHeight { get; private set; }
    private readonly bool diagnosticMode;
    public ShellController(ShellWindow window, MainViewModel vm, bool diagnosticMode = false, Func<Point?>? pointerPosition = null)
    {
        this.diagnosticMode = diagnosticMode;
        this.pointerPosition = pointerPosition ?? ReadPointerPosition;
        this.window = window; this.vm = vm; window.Controller = this;
        VisibleWidth = window.Width; VisibleHeight = window.Height;
        hwnd = new WindowInteropHelper(window).EnsureHandle(); source = HwndSource.FromHwnd(hwnd)!; source.AddHook(Hook);
        NativeWindow.SetNoActivate(hwnd, true);
        // Routed mouse events can change when the HWND moves or a child is revealed.
        // Use them only to wake the screen-position check, not to close the preview.
        window.MouseEnter += (_, _) => { if (!diagnosticMode || pointerPosition is not null) { hover.Start(); UpdateHover(); } };
        window.MouseLeave += (_, _) => { if (hover.IsEnabled) UpdateHover(); };
        window.Deactivated += async (_, _) =>
        {
            await window.Dispatcher.InvokeAsync(async () =>
            {
                if (!diagnosticMode && !window.IsMenuOpen && !window.HasLoginPopup && !vm.RequestingLocation && settings is null && vm.Expanded && !window.IsKeyboardFocusWithin && !HasOwnedForeground()) await Collapse();
            }, DispatcherPriority.Background);
        };
        window.PreviewKeyDown += KeyDown;
        window.Closing += (_, e) => { if (!closing) { e.Cancel = true; _ = Collapse(); } };
        hover.Tick += (_, _) => UpdateHover();
        notificationExpiry.Tick += (_, _) =>
        {
            if (notification is null) { notificationExpiry.Stop(); return; }
            if (!vm.IsNotificationCurrent(notification)) { DismissNotification(); return; }
            if (PointerInside(VisibleWidth, VisibleHeight)) notificationStarted = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(notificationStarted) >= notification.Duration) DismissNotification();
        };
        displayRefresh.Tick += (_, _) => RefreshDisplay();
        tick.Tick += (_, _) => Tick(); tick.Start();
        SystemEvents.SessionSwitch += SessionSwitch; SystemEvents.PowerModeChanged += PowerChanged; SystemEvents.DisplaySettingsChanged += DisplayChanged;
        SystemEvents.UserPreferenceChanged += ThemeChanged;
        vm.SettingsRequested += OpenSettings; vm.SettingsChanged += ApplySettings; vm.PopupRequested += ShowPopup;
        vm.OpenTabRequested += OpenTab;
        vm.PropertyChanged += VmChanged;
        tray = new Forms.NotifyIcon { Text = "Windows Notch", Icon = System.Drawing.SystemIcons.Application, Visible = true };
        var menu = new Forms.ContextMenuStrip(); menu.Items.Add("Open", null, (_, _) => Dispatch(Expand)); menu.Items.Add("Hide / show", null, (_, _) => Dispatch(ToggleHidden)); menu.Items.Add("Settings", null, (_, _) => Dispatch(OpenSettings)); menu.Items.Add(new Forms.ToolStripSeparator()); menu.Items.Add("Exit", null, async (_, _) => await Exit()); tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_, _) => Dispatch(Expand);
        ApplySettings(); Compact();
    }
    private static Point? ReadPointerPosition() => NativeWindow.GetCursorPos(out var point) ? new Point(point.X, point.Y) : null;
    private void ResetHover()
    {
        hover.Stop(); hoverStarted = leaveStarted = null;
        vm.PreviewClosed();
    }
    private void UpdateHover()
    {
        if (closing || hidden || vm.Suppressed || vm.Expanded || notification is not null) { ResetHover(); return; }
        if (pointerPosition() is not { } point || !NativeWindow.GetWindowRect(hwnd, out var bounds))
        { hoverStarted = leaveStarted = null; return; }
        var scale = NativeWindow.GetDpiForWindow(hwnd) / 96d;
        var x = (point.X - (bounds.Left + bounds.Right) / 2d) / scale;
        var y = (point.Y - bounds.Top) / scale;
        // While open, keep a stable destination-sized hover area and a small edge
        // tolerance. The animated mask and child controls must not move that area.
        var width = preview || waitForPointerExit ? targetWidth : VisibleWidth;
        var height = preview || waitForPointerExit ? targetHeight : VisibleHeight;
        var margin = preview ? 4 : 0;
        var inside = Math.Abs(x) <= width / 2 + margin && y >= 0 && y <= height + margin;
        // Closing under a stationary pointer must stay closed until it leaves.
        // Native resize events can otherwise immediately reopen the hover panel.
        if (waitForPointerExit)
        {
            if (!inside) { waitForPointerExit = false; ResetHover(); }
            return;
        }
        // Diagnostic cursors are synthetic; their hit test must not depend on
        // whichever real desktop window happens to cover that screen position.
        if (!preview && inside && !diagnosticMode)
            inside = NativeWindow.WindowFromPoint(new((int)point.X, (int)point.Y)) == hwnd;
        if (inside)
        {
            hover.Start();
            leaveStarted = null;
            if (preview) return;
            hoverStarted ??= Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(hoverStarted.Value) < TimeSpan.FromMilliseconds(140)) return;
            hoverStarted = null; preview = true;
            vm.PreviewOpened(); Resize(PreviewWidth, vm.PreviewHeight, true);
        }
        else
        {
            hoverStarted = null;
            if (!preview) { ResetHover(); return; }
            if (window.IsMenuOpen) { leaveStarted = null; return; }
            leaveStarted ??= Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(leaveStarted.Value) < TimeSpan.FromMilliseconds(180)) return;
            ResetHover(); preview = false; Compact();
        }
    }
    private bool PointerInside(double width, double height)
    {
        if (pointerPosition() is not { } point || !NativeWindow.GetWindowRect(hwnd, out var bounds)) return false;
        var scale = NativeWindow.GetDpiForWindow(hwnd) / 96d;
        return Math.Abs(point.X - (bounds.Left + bounds.Right) / 2d) <= width * scale / 2
            && point.Y >= bounds.Top && point.Y <= bounds.Top + height * scale;
    }
    private void Dispatch(Action action) => window.Dispatcher.BeginInvoke(action);
    private bool HasOwnedForeground()
    {
        var foreground = NativeWindow.GetForegroundWindow();
        return NativeWindow.GetWindow(foreground, 4) == hwnd || foreground == hwnd;
    }
    private void VmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(vm.Pill))
        {
            if (!vm.Expanded && !preview && notification is null) Resize(vm.Pill.Width,vm.Pill.Height,true);
        }
        if (e.PropertyName is nameof(vm.MusicExpanded) or nameof(vm.SelectedTab) && vm.Expanded) ResizeExpanded();
        if (e.PropertyName == nameof(vm.PreviewHeight) && preview && !vm.Expanded && notification is null) Resize(PreviewWidth,vm.PreviewHeight,true);
    }
    private void Tick()
    {
        var currentDisplay = ReadDisplayStamp();
        if (displayStamp != currentDisplay) { displayStamp = currentDisplay; QueueDisplayRefresh(); }
        fullscreen = !diagnosticMode && NativeWindow.ForegroundFullscreen(hwnd, vm.Settings.Monitor);
        var suppress = locked || fullscreen;
        if (vm.Suppressed != suppress)
        {
            vm.Suppressed = suppress;
            if (suppress) { ClearNotifications(); _ = Collapse(); window.Hide(); }
            else if (!hidden) { window.Show(); Compact(); }
        }
        if (vm.Suppressed) return;
        vm.Tick();
        // A transparent HWND resize can lose WPF's next MouseEnter. Recover from
        // the actual cursor on the existing slow tick, then poll only while hot.
        if (!hover.IsEnabled && (!diagnosticMode || pointerPosition() is not null)) UpdateHover();
    }
    private void SessionSwitch(object sender, SessionSwitchEventArgs e) => Dispatch(() =>
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionLogoff) locked = true;
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.SessionLogon) locked = false;
        Tick();
    });
    private void PowerChanged(object sender, PowerModeChangedEventArgs e) => Dispatch(() => { if (e.Mode == PowerModes.Suspend) { locked = true; Tick(); } else if (e.Mode == PowerModes.Resume) { locked = false; vm.Resumed(); Tick(); RefreshDisplay(); } });
    private void DisplayChanged(object? sender, EventArgs e) => Dispatch(QueueDisplayRefresh);
    private void ThemeChanged(object sender, UserPreferenceChangedEventArgs e) => Dispatch(TaskbarTheme.Apply);
    private (string, int, int, int, int, uint) ReadDisplayStamp()
    {
        var screen = NativeWindow.SelectScreen(vm.Settings.Monitor); var b = screen.Bounds;
        return (screen.DeviceName, b.Left, b.Top, b.Width, b.Height, NativeWindow.GetDpiForWindow(hwnd));
    }
    private void QueueDisplayRefresh()
    {
        if (closing) return;
        displayRefresh.Stop(); displayRefresh.Start();
    }
    private void RefreshDisplay()
    {
        displayRefresh.Stop();
        if (closing || hidden || vm.Suppressed) return;
        // Let WPF finish WM_DPICHANGED (including its suggested rectangle) before
        // fitting and anchoring the notch in the new monitor's coordinate system.
        window.InvalidateMeasure();
        if (vm.Expanded) ResizeExpanded();
        else if (notification is not null) Resize(360, notification.Height, false);
        else if (preview) Resize(PreviewWidth, vm.PreviewHeight, false);
        else Resize(vm.Pill.Width, vm.Pill.Height, false);
        Reposition(); displayStamp = ReadDisplayStamp();
    }
    public void ApplySettings()
    {
        Motion.Mode=vm.Settings.MotionMode;
        NativeWindow.UnregisterHotKey(hwnd, 1); NativeWindow.UnregisterHotKey(hwnd, 2);
        var errors = new List<string>();
        if (!Register(vm.Settings.ToggleShortcut, 1)) errors.Add("Open shortcut is invalid or already registered.");
        if (!Register(vm.Settings.HideShortcut, 2)) errors.Add("Hide shortcut is invalid or already registered.");
        if (errors.Count > 0) vm.Status = string.Join(" ", errors) + " Use the tray menu and edit Settings.";
        Trace("hotkeys: " + (errors.Count == 0 ? "registered" : string.Join(" ", errors)));
        RefreshDisplay();
    }
    private bool Register(string shortcut, int id)
    {
        try
        {
            var gesture = (KeyGesture?)new KeyGestureConverter().ConvertFromInvariantString(shortcut.Replace("Backspace", "Back", StringComparison.OrdinalIgnoreCase)); if (gesture is null || gesture.Modifiers == ModifierKeys.None) return false;
            uint mods = 0x4000; if (gesture.Modifiers.HasFlag(ModifierKeys.Control)) mods |= 2; if (gesture.Modifiers.HasFlag(ModifierKeys.Alt)) mods |= 1; if (gesture.Modifiers.HasFlag(ModifierKeys.Shift)) mods |= 4;
            if (gesture.Modifiers.HasFlag(ModifierKeys.Windows)) mods |= 8;
            return NativeWindow.RegisterHotKey(hwnd, id, mods, (uint)KeyInterop.VirtualKeyFromKey(gesture.Key));
        }
        catch (Exception ex) when (ex is NotSupportedException or FormatException or ArgumentException) { Trace("shortcut parse failed: " + ex.GetType().Name); return false; }
    }
    private nint Hook(nint h, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case 0x0312: if (wParam.ToInt32() == 1) { if (vm.Expanded) _ = Collapse(); else Expand(); } else if (wParam.ToInt32() == 2) ToggleHidden(); handled = true; break;
            case 0x0021: if (!vm.Expanded) { handled = true; return new nint(3); } break;
            case 0x02E0: case 0x007E: QueueDisplayRefresh(); break;
        }
        return 0;
    }
    public void Expand()
    {
        Trace($"expand requested; locked={locked}, fullscreen={fullscreen}");
        if (locked || fullscreen) return;
        hidden = false; ResetHover(); preview = false; waitForPointerExit = false; ClearNotifications();
        vm.Expanded = true; NativeWindow.SetNoActivate(hwnd, false); window.Show(); ResizeExpanded(); window.Activate(); window.Focus();
        _ = vm.ForegroundOpenedAsync();
        Trace($"expanded; visible={window.IsVisible}, bounds={window.Width}x{window.Height}");
    }
    public void ExpandCodex() { vm.SelectedTab = 3; Expand(); }
    private void OpenTab(int index) { vm.SelectedTab = index; Expand(); }
    private void ResizeExpanded() => Resize(vm.SelectedTab == 2 && vm.MusicExpanded ? 760 : 520, vm.SelectedTab == 2 && vm.MusicExpanded ? 560 : 390, true);
    public async Task Collapse()
    {
        ResetHover(); vm.Expanded = false; preview = false; NativeWindow.SetNoActivate(hwnd, true); Compact();
        waitForPointerExit = true;
        if (!diagnosticMode || pointerPosition() is not null) { hover.Start(); UpdateHover(); }
        await vm.FlushAsync();
        Trace("collapsed");
    }
    private void Compact()
    {
        if (notification is not null) Resize(360,notification.Height,true);
        else Resize(vm.Pill.Width,vm.Pill.Height,true);
    }
    private void Resize(double w, double h, bool animate)
    {
        var designWidth = w; var designHeight = h;
        var screen = NativeWindow.EnsureMonitor(hwnd, vm.Settings.Monitor);
        var dpiScale = Math.Max(96, NativeWindow.GetDpiForWindow(hwnd)) / 96d;
        var fit = ViewportFit.Within(w, h, screen.Bounds.Width / dpiScale,
            (Math.Min(screen.Bounds.Bottom, screen.WorkingArea.Bottom) - screen.Bounds.Top) / dpiScale);
        w = fit.Width; h = fit.Height;
        var state = (vm.Expanded, preview, notification);
        if (targetWidth == w && targetHeight == h && targetContentScale == fit.Scale && targetState == state)
        {
            if (!animate || !Motion.Allowed) FinishResize();
            return;
        }
        var blend = animate && Motion.Allowed && VisibleWidth > 0 && VisibleHeight > 0;
        if (blend) window.CaptureOutgoingContent();
        fromWidth = VisibleWidth; fromHeight = VisibleHeight;
        fromRadius = visibleRadius;
        configuringTransition=true;
        window.BeginAnimation(ShellWindow.TransitionProgressProperty, null);
        window.SetValue(ShellWindow.TransitionProgressProperty, 0d);
        configuringTransition=false;
        targetWidth=w; targetHeight=h; targetContentScale=fit.Scale; targetRadius=(vm.Expanded ? 22 : preview || notification is not null ? 20 : 11) * fit.Scale;
        targetState = state;
        var version=++resizeVersion;
        window.SetTransitioning(true);
        window.ContentOpacity=0;
        window.SetNotification(notification);
        window.ShowState(vm.Expanded, preview, notification is not null);
        window.SetViewport(designWidth,designHeight,targetContentScale);
        if (!blend)
        { FinishResize(); return; }
        window.Width = Math.Max(window.Width,Math.Max(fromWidth,w));
        window.Height = Math.Max(window.Height,Math.Max(fromHeight,h));
        window.UpdateLayout();
        Reposition(); RenderTransition(0);
        var animation = new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(w > fromWidth || h > fromHeight ? 280 : 230));
        animation.Completed += (_, _) =>
        {
            if(version!=resizeVersion) return;
            FinishResize();
        };
        window.BeginAnimation(ShellWindow.TransitionProgressProperty,animation);
    }
    internal void RenderTransition(double progress)
    {
        if (configuringTransition || double.IsNaN(targetWidth)) return;
        progress=Math.Clamp(progress,0,1);
        // A critically damped spring settles into the destination without a size
        // overshoot. Silhouette and both content layers share this one clock.
        const double spring = 7.5;
        var eased=(1-(1+spring*progress)*Math.Exp(-spring*progress))/(1-(1+spring)*Math.Exp(-spring));
        VisibleWidth=fromWidth+(targetWidth-fromWidth)*eased;
        VisibleHeight=fromHeight+(targetHeight-fromHeight)*eased;
        visibleRadius=fromRadius+(targetRadius-fromRadius)*eased;
        window.SetProfile(VisibleWidth,VisibleHeight,visibleRadius);
        window.BlendContent(eased);
    }
    private void FinishResize()
    {
        configuringTransition=true;
        window.BeginAnimation(ShellWindow.TransitionProgressProperty,null);
        window.SetValue(ShellWindow.TransitionProgressProperty,1d);
        configuringTransition=false;
        window.FinishContentTransition();
        VisibleWidth=targetWidth; VisibleHeight=targetHeight; visibleRadius=fromRadius=targetRadius;
        window.Width=targetWidth; window.Height=targetHeight;
        window.UpdateLayout();
        Reposition(); window.SetTransitioning(false);
    }
    private void Reposition()
    {
        if (hidden || vm.Suppressed) return;
        var width = window.Width; var height = window.Height;
        NativeWindow.Place(hwnd, vm.Settings.Monitor, width, height);
        // Native moves across unlike DPIs can update Window's size properties before
        // WPF has finished layout. Keep the intended size in DIPs and remeasure once.
        window.Width = width; window.Height = height; window.UpdateLayout();
        window.SetProfile(VisibleWidth, VisibleHeight, visibleRadius);
    }
    public void ToggleHidden()
    {
        hidden = !hidden;
        if (hidden) { ClearNotifications(); _ = Collapse(); window.Hide(); }
        else if (!vm.Suppressed) { window.Show(); Compact(); }
    }
    private async void KeyDown(object sender, KeyEventArgs e)
    {
        if (!vm.Expanded) return;
        if (e.Key == Key.Escape && !window.IsMenuOpen) { if (!window.DismissDropdown()) await Collapse(); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key >= Key.D1 && e.Key <= Key.D9 && e.Key - Key.D1 < vm.Tabs.Count) { vm.SelectedTab = e.Key - Key.D1; e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.N && vm.SelectedTab is 0 or 1 or 6)
        {
            e.Handled = true;
            if (vm.SelectedTab == 0) await vm.NewNoteCommand.ExecuteAsync(null);
            else if (vm.SelectedTab == 6) await vm.NewSnippetCommand.ExecuteAsync(null);
            else vm.QuickTaskCommand.Execute(null);
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F && vm.SelectedTab is 0 or 6) { e.Handled = true; await vm.FocusSearchAsync(); }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S) { e.Handled = true; await vm.FlushAsync(); }
    }
    public void BrowserShortcut(Key key, ModifierKeys modifiers)
    {
        if (key == Key.Escape) _ = Collapse();
        else if (modifiers == ModifierKeys.Control && key is >= Key.D1 and <= Key.D9 && key - Key.D1 < vm.Tabs.Count) vm.SelectedTab = key - Key.D1;
    }
    public void OpenSettings()
    {
        if (settings is not null) { settings.Activate(); return; }
        settings = new SettingsWindow(vm) { Owner = window }; settings.Closed += (_, _) => settings = null; settings.Show(); settings.Activate();
    }
    private void ShowPopup(IslandNotification message)
    {
        if (vm.Suppressed || hidden) return;
        pendingNotifications.RemoveAll(x => !vm.IsNotificationCurrent(x));
        if (notification is not null && !vm.IsNotificationCurrent(notification)) notification = null;
        if (notification is not null && message.Key != notification.Key && message.Priority <= notification.Priority)
        {
            QueueNotification(message);
            return;
        }
        if (notification is not null && notification.Key != message.Key && notification.Kind == NotificationKind.Allowance)
            QueueNotification(notification);
        pendingNotifications.RemoveAll(x => x.Key == message.Key);
        notification = message;
        notificationStarted = Stopwatch.GetTimestamp();
        ResetHover(); preview = false;
        notificationExpiry.Start();
        if (vm.Expanded) ResizeExpanded(); else Compact();
    }
    public void DismissNotification()
    {
        pendingNotifications.RemoveAll(x => !vm.IsNotificationCurrent(x));
        notification = pendingNotifications.OrderByDescending(x => x.Priority).FirstOrDefault();
        if (notification is not null) pendingNotifications.Remove(notification);
        notificationStarted = Stopwatch.GetTimestamp();
        if (notification is null) notificationExpiry.Stop();
        if (vm.Expanded) ResizeExpanded(); else Compact();
        if (notification is null)
        {
            waitForPointerExit = true;
            if (!diagnosticMode || pointerPosition() is not null) hover.Start();
        }
    }
    private void QueueNotification(IslandNotification message)
    {
        pendingNotifications.RemoveAll(x => x.Key == message.Key);
        if (pendingNotifications.Count < 8) pendingNotifications.Add(message);
    }
    private void ClearNotifications()
    {
        notificationExpiry.Stop(); notification = null; pendingNotifications.Clear();
    }
    public async Task Exit()
    {
        if (!window.Dispatcher.CheckAccess()) { await window.Dispatcher.InvokeAsync(Exit).Task.Unwrap(); return; }
        if (!await vm.FlushAsync()) return;
        closing = true; Dispose(); await vm.DisposeAsync(); window.Close(); Application.Current.Shutdown();
    }
    public void Dispose()
    {
        closing=true;
        tick.Stop(); displayRefresh.Stop(); ResetHover(); ClearNotifications(); settings?.Close(); window.DisposeBrowsers();
        window.BeginAnimation(ShellWindow.TransitionProgressProperty,null);
        NativeWindow.UnregisterHotKey(hwnd, 1); NativeWindow.UnregisterHotKey(hwnd, 2); source.RemoveHook(Hook);
        SystemEvents.SessionSwitch -= SessionSwitch; SystemEvents.PowerModeChanged -= PowerChanged; SystemEvents.DisplaySettingsChanged -= DisplayChanged;
        SystemEvents.UserPreferenceChanged -= ThemeChanged;
        vm.SettingsRequested -= OpenSettings; vm.SettingsChanged -= ApplySettings; vm.PopupRequested -= ShowPopup; vm.PropertyChanged -= VmChanged;
        vm.OpenTabRequested -= OpenTab;
        tray.Visible = false; tray.Dispose();
    }
    private void Trace(string state)
    {
        // Opt-in test diagnostics only; no content or account values are written.
        var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, "--data-root");
        if (index < 0 || index + 1 >= args.Length) return;
        try { File.AppendAllText(Path.Combine(args[index + 1], "Logs", "shell.log"), $"{DateTimeOffset.UtcNow:O} {state}\n"); } catch (IOException) { }
    }
}
