using System.IO;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Notch.Infrastructure.Windows;
using Forms = System.Windows.Forms;
using Notch.App.ViewModels;
using System.Diagnostics;
using System.Windows.Media.Animation;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using Notch.Core;
namespace Notch.App;
public static class Diagnostics
{
    private static object RenderProfile(ShellWindow window, string path)
    {
        var shell = (NotchBorder)window.Content;
        var dpi = VisualTreeHelper.GetDpi(window);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth*dpi.DpiScaleX),
            (int)Math.Ceiling(window.ActualHeight*dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var pixels = new byte[bitmap.PixelWidth*bitmap.PixelHeight*4]; bitmap.CopyPixels(pixels,bitmap.PixelWidth*4,0);
        var mismatchedEdgePixels=0;
        for(var y=0;y<bitmap.PixelHeight;y++)
            for(var x=0;x<bitmap.PixelWidth/2;x++)
                if(Math.Abs(pixels[(y*bitmap.PixelWidth+x)*4+3]-pixels[(y*bitmap.PixelWidth+bitmap.PixelWidth-1-x)*4+3])>2) mismatchedEdgePixels++;
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var file=File.Create(path)) encoder.Save(file);
        return new { window.Width,window.Height,window.ActualWidth,window.ActualHeight,shellWidth=shell.ActualWidth,shellHeight=shell.ActualHeight,
            profile=shell.Profile.Bounds.ToString(),contentClip=shell.Child?.Clip?.Bounds.ToString(),usesOpacityMask=shell.OpacityMask is not null,dpi=dpi.PixelsPerInchX,mismatchedEdgePixels };
    }
    private static bool NativeProfileMatches(ShellWindow window)
    {
        var hwnd=new System.Windows.Interop.WindowInteropHelper(window).Handle;var scale=NativeWindow.GetDpiForWindow(hwnd)/96d;
        if (!NativeWindow.GetWindowRect(hwnd, out var bounds)) return false;
        return window.AllowsTransparency
            && NativeWindow.WindowFromPoint(new(bounds.Left+(int)scale,bounds.Top+(int)(12*scale))) != hwnd
            && NativeWindow.WindowFromPoint(new((bounds.Left+bounds.Right)/2,bounds.Top+(int)(12*scale))) == hwnd;
    }
    public static async Task SmokeAsync(ShellWindow window, MainViewModel vm, ShellController controller, string output, bool music)
    {
        await Task.Delay(1000);
        var expanded = new { window.Width, window.Height, dpi = NativeWindow.GetDpiForWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle) };
        var expandedProfile=NativeProfileMatches(window);
        var expandedRender=RenderProfile(window,Path.ChangeExtension(output,"expanded.png"));
        var intermediateWidths=new List<double>();
        for(var i=0;i<3;i++) { await controller.Collapse();await Task.Delay(45);intermediateWidths.Add(controller.VisibleWidth);controller.Expand();await Task.Delay(45); }
        await controller.Collapse();
        await Task.Delay(400);
        var compactRender=RenderProfile(window,Path.ChangeExtension(output,"compact.png"));
        var motion=new {rapidReversalCount=3,intermediateWidths,interpolatedFramesObserved=intermediateWidths.Any(w=>w>vm.Pill.Width+.5 && w<519.5),compactWidth=window.Width,compactHeight=window.Height,nativeExpandedProfile=expandedProfile,nativeCompactProfile=NativeProfileMatches(window),animationsEnabled=Motion.Allowed,diagnosticAnimationOverride=Motion.DiagnosticOverride};
        await Task.Delay(10000); // allow startup/JIT/layout work to settle before sampling idle
        using var process = Process.GetCurrentProcess();
        var cpu = process.TotalProcessorTime; var start = DateTimeOffset.UtcNow;
        var beforeMusic = window.BrowserDiagnostics;
        object? afterSpotify = null;
        await Task.Delay(20000);
        process.Refresh();
        var idle = new { seconds = (DateTimeOffset.UtcNow-start).TotalSeconds,
            cpuPercent = (process.TotalProcessorTime-cpu).TotalSeconds/(DateTimeOffset.UtcNow-start).TotalSeconds/Environment.ProcessorCount*100,
            memoryMiB = process.WorkingSet64/1048576d, window.Width, window.Height };
        if (music)
        {
            vm.SelectedTab = 2; vm.MusicSection = 0; controller.Expand();
            await Task.Delay(12000);
            afterSpotify = window.BrowserDiagnostics;
            vm.MusicSection = 1;
            await Task.Delay(12000);
            vm.MusicExpanded = true;
            await Task.Delay(300);
        }
        var report = new { testedAtUtc = DateTimeOffset.UtcNow, diagnosticMode = true, expanded, expandedRender, compactRender, motion, idle, beforeMusic, afterSpotify, afterMusic = window.BrowserDiagnostics,
            musicExpanded = new { window.Width, window.Height }, accountLoginTested = false, fullTrackPlaybackTested = false };
        await File.WriteAllTextAsync(output, JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
        await controller.Exit();
    }
    public static async Task DisplaysAsync(ShellWindow window, MainViewModel vm, ShellController controller, string output)
    {
        // Isolated --smoke-displays profiles only: exercise real 100%/200% HWND
        // transitions without changing Windows' primary-display configuration.
        vm.Settings.MotionMode=MotionMode.Reduced;vm.SelectedTab=3;
        var snapshots=new List<object>();var allPassed=true;var index=0;
        void Capture(string requested,string state)
        {
            window.UpdateLayout();
            var hwnd=new System.Windows.Interop.WindowInteropHelper(window).Handle;
            NativeWindow.GetWindowRect(hwnd,out var rect);
            var screen=NativeWindow.SelectScreen(vm.Settings.Monitor);var b=screen.Bounds;
            var nativeDpi=NativeWindow.GetDpiForWindow(hwnd);var scale=nativeDpi/96d;
            var wpfDpi=VisualTreeHelper.GetDpi(window).PixelsPerInchX;
            var centered=Math.Abs((rect.Left+rect.Right)/2d-(b.Left+b.Right)/2d)<=1;
            var inside=rect.Left>=b.Left && rect.Right<=b.Right && rect.Top==b.Top && rect.Bottom<=screen.WorkingArea.Bottom;
            var fit=ViewportFit.Within(vm.Expanded?520:vm.Pill.Width,vm.Expanded?390:vm.Pill.Height,b.Width/scale,(screen.WorkingArea.Bottom-b.Top)/scale);
            var sizeMatches=Math.Abs(rect.Right-rect.Left-window.Width*scale)<=1 && Math.Abs(rect.Bottom-rect.Top-window.Height*scale)<=1
                && Math.Abs(window.Width-fit.Width)<1 && Math.Abs(window.Height-fit.Height)<1;
            bool? clockFits=null;
            if(!vm.Expanded && vm.Pill.IsIdle)
            {
                var text=(TextBlock)window.FindName("PillText");var root=(NotchBorder)window.Content;
                var bounds=text.TransformToAncestor(root).TransformBounds(new Rect(text.RenderSize));
                clockFits=new[]{bounds.TopLeft,bounds.TopRight,bounds.BottomLeft,bounds.BottomRight}.All(root.Profile.FillContains);
            }
            var passed=centered && inside && sizeMatches && Math.Abs(wpfDpi-nativeDpi)<1 && clockFits is not false;
            allPassed &= passed;
            var render=RenderProfile(window,Path.ChangeExtension(output,$"{index++}-{state}.png"));
            snapshots.Add(new {requested,state,selected=screen.DeviceName,screen.Primary,bounds=b.ToString(),nativeDpi,wpfDpi,centered,inside,sizeMatches,clockFits,passed,render});
        }
        var monitors=Forms.Screen.AllScreens.Select(s=>(string?)s.DeviceName).Concat([null,"not-a-connected-monitor"]).ToArray();
        foreach(var monitor in monitors)
        {
            vm.Settings.Monitor=monitor;controller.ApplySettings();await Task.Delay(350);
            controller.Expand();await Task.Delay(350);Capture(monitor??"primary","expanded");
            await controller.Collapse();await Task.Delay(250);
            vm.Pill=PillPresentation.Create([],null,DateTimeOffset.UtcNow) with {Text="23:59"};
            Capture(monitor??"primary","clock");
        }
        vm.Settings.Monitor=null;controller.ApplySettings();await Task.Delay(350);Capture("primary restored","clock");
        await File.WriteAllTextAsync(output,JsonSerializer.Serialize(new {testedAtUtc=DateTimeOffset.UtcNow,allPassed,snapshots},new JsonSerializerOptions {WriteIndented=true}));
        await controller.Exit();
    }
    public static async Task RunAsync(IServiceProvider services, string output)
    {
        var media = services.GetRequiredService<MediaProvider>(); await media.InitializeAsync();
        using var sampler = await Task.Run(() => new PerformanceSampler());
        var first = await Task.Run(sampler.Sample); await Task.Delay(1200); var second = await Task.Run(sampler.Sample);
        var usage = services.GetRequiredService<CodexUsageClient>(); await usage.RefreshAsync(true);
        if (!usage.Snapshot.Connected) { await Task.Delay(3200); await usage.RefreshAsync(true); }
        var report = new
        {
            testedAtUtc = DateTimeOffset.UtcNow,
            windowsVersion = Environment.OSVersion.Version.ToString(),
            administrator = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator),
            displays = Forms.Screen.AllScreens.Select(s => new { s.DeviceName, s.Bounds, dpiScale = NativeWindow.Scale(s), s.Primary }),
            media = new { media.Status, sessionCount = media.Sessions.Count, sources = media.Sessions.Select(x => x.Source).Distinct().ToArray() },
            metrics = new { cpuAvailable = second.Cpu is not null, ramAvailable = second.RamPercent is not null, gpuAvailable = second.Gpu is not null, diskAvailable = second.DiskBytesPerSecond is not null, networkAvailable = second.NetworkBytesPerSecond is not null, initialCpuUnavailable = first.Cpu is null, temperatures = second.Temperatures.Select(t => new { t.Name, t.Provider }) },
            codex = new { usage.Snapshot.Connected, usage.Snapshot.Status, quotaWindows = usage.Snapshot.Windows.Length, dailyBucketsAvailable = usage.Snapshot.Tokens.Days is not null, lifetimeReported = usage.Snapshot.Tokens.Lifetime is not null, completionVerified = services.GetRequiredService<SettingsStore>().Value.CompletionVerified }
        };
        await File.WriteAllTextAsync(Path.GetFullPath(output), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        await media.DisposeAsync(); await usage.DisposeAsync();
    }
}
