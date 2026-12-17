using System.Windows;
using AecPdfStudio.Core.Services;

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
