using System.Windows;
using Microsoft.Win32;
using Notch.Infrastructure.Windows;

namespace Notch.App;

public interface IUserInteraction
{
    bool Confirm(string message);
    void CopyText(string text);
    string PasteText();
    string? SaveBackup();
    string? OpenBackup();
    void Open(string path);
    bool StickyNotes();
}
public sealed class UserInteraction : IUserInteraction
{
    public bool Confirm(string message) => MessageBox.Show(message, "Windows Notch", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    public void CopyText(string text) => Clipboard.SetText(text);
    public string PasteText() => Clipboard.ContainsText() ? Clipboard.GetText() : "";
    public string? SaveBackup() { var dialog = new SaveFileDialog { Filter = "Notch backup (*.zip)|*.zip", FileName = "Notch-backup-" + DateTime.Now.ToString("yyyy-MM-dd") + ".zip" }; return dialog.ShowDialog() == true ? dialog.FileName : null; }
    public string? OpenBackup() { var dialog = new OpenFileDialog { Filter = "Notch backup (*.zip)|*.zip" }; return dialog.ShowDialog() == true ? dialog.FileName : null; }
    public void Open(string path) => WindowsServices.Open(path);
    public bool StickyNotes() => WindowsServices.OpenStickyNotes();
}
