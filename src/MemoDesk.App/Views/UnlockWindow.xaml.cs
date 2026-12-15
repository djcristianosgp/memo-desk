using System.Windows;
using System.Windows.Input;
using MemoDesk.Core.Security;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace MemoDesk.App.Views;

public partial class UnlockWindow : Window
{
    private readonly string _expectedHash;

    public UnlockWindow(string userName, string expectedHash)
    {
        InitializeComponent();
        _expectedHash = expectedHash;
        GreetingText.Text = string.IsNullOrWhiteSpace(userName) ? "Notas protegidas" : $"Olá, {userName}";
        Loaded += (_, _) => PasswordInput.Focus();
    }

    private void OnPasswordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnUnlockClick(sender, e);
    }

    private void OnUnlockClick(object sender, RoutedEventArgs e)
    {
        if (PasswordHasher.Verify(PasswordInput.Password, _expectedHash))
        {
            DialogResult = true;
            Close();
            return;
        }

        ErrorText.Visibility = Visibility.Visible;
        PasswordInput.Clear();
        PasswordInput.Focus();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
