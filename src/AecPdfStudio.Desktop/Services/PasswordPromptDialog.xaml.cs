using System.Windows;

namespace AecPdfStudio.Desktop.Services;

public partial class PasswordPromptDialog : Window
{
    public PasswordPromptDialog(string fileName, bool isRetry)
    {
        InitializeComponent();
        PromptMessage.Text = isRetry
            ? $"Incorrect password for '{fileName}'. Please try again:"
            : $"'{fileName}' is encrypted. Enter the document password:";
        Loaded += (_, _) => PasswordInput.Focus();
    }

    public string Password => PasswordInput.Password;

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
