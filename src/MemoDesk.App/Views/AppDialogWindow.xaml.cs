using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WpfApplication = System.Windows.Application;

namespace MemoDesk.App.Views;

public enum AppDialogKind
{
    Info,
    Question,
    Warning,
    Error
}

public enum AppDialogButtons
{
    Ok,
    YesNo
}

public partial class AppDialogWindow : Window
{
    public bool IsConfirmed { get; private set; }

    public AppDialogWindow(
        string message,
        string title = "MemoDesk",
        AppDialogKind kind = AppDialogKind.Info,
        AppDialogButtons buttons = AppDialogButtons.Ok)
    {
        InitializeComponent();

        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;

        ApplyKindVisuals(kind);
        ApplyButtons(buttons);
    }

    private void ApplyKindVisuals(AppDialogKind kind)
    {
        var (glyph, bgKey, fgKey) = kind switch
        {
            AppDialogKind.Question => ("?", "SecondaryContainerBrush", "OnSecondaryContainerBrush"),
            AppDialogKind.Warning => ("!", "WarningContainerBrush", "OnWarningContainerBrush"),
            AppDialogKind.Error => ("✕", "ErrorContainerBrush", "OnErrorContainerBrush"),
            _ => ("i", "PrimaryContainerBrush", "OnPrimaryContainerBrush")
        };

        IconGlyph.Text = glyph;
        IconBadge.SetResourceReference(BackgroundProperty, bgKey);
        IconGlyph.SetResourceReference(ForegroundProperty, fgKey);
    }

    private void ApplyButtons(AppDialogButtons buttons)
    {
        if (buttons == AppDialogButtons.Ok)
        {
            SecondaryButton.Visibility = Visibility.Collapsed;
            PrimaryButton.Content = "OK";
            PrimaryButton.IsCancel = true;
        }
        else
        {
            SecondaryButton.Visibility = Visibility.Visible;
            SecondaryButton.Content = "Não";
            PrimaryButton.Content = "Sim";
        }
    }

    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void OnPrimaryClick(object sender, RoutedEventArgs e)
    {
        IsConfirmed = true;
        DialogResult = true;
        Close();
    }

    private void OnSecondaryClick(object sender, RoutedEventArgs e)
    {
        IsConfirmed = false;
        DialogResult = false;
        Close();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        IsConfirmed = false;
        DialogResult = false;
        Close();
    }
}

public static class AppDialog
{
    public static void ShowInfo(string message, string title = "MemoDesk", Window? owner = null)
        => ShowCore(message, title, AppDialogKind.Info, AppDialogButtons.Ok, owner);

    public static void ShowWarning(string message, string title = "Aviso — MemoDesk", Window? owner = null)
        => ShowCore(message, title, AppDialogKind.Warning, AppDialogButtons.Ok, owner);

    public static void ShowError(string message, string title = "Erro — MemoDesk", Window? owner = null)
        => ShowCore(message, title, AppDialogKind.Error, AppDialogButtons.Ok, owner);

    public static bool Confirm(
        string message,
        string title = "Confirmar — MemoDesk",
        AppDialogKind kind = AppDialogKind.Question,
        Window? owner = null)
        => ShowCore(message, title, kind, AppDialogButtons.YesNo, owner);

    private static bool ShowCore(
        string message,
        string title,
        AppDialogKind kind,
        AppDialogButtons buttons,
        Window? owner)
    {
        var resolvedOwner = owner ?? ResolveOwnerWindow();
        var win = new AppDialogWindow(message, title, kind, buttons);
        if (resolvedOwner is not null && resolvedOwner != win && resolvedOwner.IsVisible)
        {
            win.Owner = resolvedOwner;
            win.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return win.ShowDialog() == true && win.IsConfirmed;
    }

    private static Window? ResolveOwnerWindow()
    {
        var app = WpfApplication.Current;
        if (app is null) return null;
        foreach (Window w in app.Windows)
        {
            if (w.IsActive && w.IsVisible) return w;
        }
        return app.MainWindow is { IsVisible: true } mw ? mw : null;
    }
}
