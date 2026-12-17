using System.Windows;
using AecPdfStudio.Core.Services;
using Microsoft.Win32;

namespace AecPdfStudio.Desktop.Services;

public sealed class WpfPasswordPromptService : IPasswordPromptService
{
    public string? PromptForPassword(string fileName, bool isRetry)
    {
        var dialog = new PasswordPromptDialog(fileName, isRetry)
        {
            Owner = Application.Current?.MainWindow
        };
        return dialog.ShowDialog() == true ? dialog.Password : null;
    }
}

public sealed class WpfUserNotificationService : IUserNotificationService
{
    public void ShowError(string title, string message)
    {
        MessageBox.Show(
            Application.Current?.MainWindow,
            message,
            title,
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}

public sealed class WpfSaveFileDialogService : ISaveFileDialogService
{
    public string? ShowSaveFileDialog(string defaultFileName, string filter, string title)
    {
        var dlg = new SaveFileDialog
        {
            Title = title,
            FileName = defaultFileName,
            Filter = filter
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string? ShowOpenImageDialog()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select Image for Markup",
            Filter = "Image Files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",
            CheckFileExists = true
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string? PromptForText(string title, string prompt, string defaultValue = "")
    {
        var dlg = new TextInputDialog(title, prompt, defaultValue)
        {
            Owner = Application.Current?.MainWindow
        };
        return dlg.ShowDialog() == true ? dlg.ResultText : null;
    }
}
