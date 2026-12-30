using Avalonia.Controls;

namespace Bzb.App;

public partial class MainWindow : Window
{
    private bool _allowClose;
    public Action? OnHiddenToTray { get; set; }

    public MainWindow()
    {
        InitializeComponent();
    }

    public void AllowCloseForShutdown() => _allowClose = true;

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_allowClose &&
            e.CloseReason is not (WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown))
        {
            e.Cancel = true;
            Hide();
            OnHiddenToTray?.Invoke();
            return;
        }

        base.OnClosing(e);
    }
}
