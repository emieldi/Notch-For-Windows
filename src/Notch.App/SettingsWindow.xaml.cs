using System.Windows;
using Notch.App.ViewModels;
using Notch.Core;
using Forms = System.Windows.Forms;
namespace Notch.App;
public partial class SettingsWindow : Window
{
    public SettingsWindow(MainViewModel vm)
    {
        InitializeComponent(); DataContext = vm;
        MotionPicker.ItemsSource = new[] { new MotionChoice(MotionMode.FollowWindows,$"Follow Windows (animations {(SystemParameters.ClientAreaAnimation?"on":"off")})"),new MotionChoice(MotionMode.On,"On · smooth transitions"),new MotionChoice(MotionMode.Reduced,"Reduced · minimal movement") };
        MonitorPicker.ItemsSource = new[] { new MonitorChoice(null, "Primary monitor (automatic)") }.Concat(Forms.Screen.AllScreens.Select(x => new MonitorChoice(x.DeviceName, $"{x.DeviceName} · {x.Bounds.Width} × {x.Bounds.Height}"))).ToArray();
    }
    private async void SaveAndClose(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        if (!UpdateFields(this)) { vm.Status = "Check the highlighted settings before saving."; return; }
        await vm.SaveSettingsCommand.ExecuteAsync(null);
        if (vm.Status == "Settings saved") Close();
    }
    private static bool UpdateFields(DependencyObject root)
    {
        if (root is System.Windows.Controls.TextBox text) text.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
        var valid = !System.Windows.Controls.Validation.GetHasError(root);
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++) valid = UpdateFields(System.Windows.Media.VisualTreeHelper.GetChild(root,i)) && valid;
        return valid;
    }
    private record MonitorChoice(string? Id, string Label);
    private record MotionChoice(MotionMode Mode,string Label);
}
