using System.Windows;
using OneCOverlayClient.ViewModels;

namespace OneCOverlayClient.Views;

public partial class SettingsWindow : Window
{
    private readonly ServerSettingsViewModel _viewModel;

    public bool ServerAddressChanged => _viewModel.ServerAddressChanged;

    public SettingsWindow(ServerSettingsViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.Saved += OnSaved;
    }

    private void OnSaved(object? sender, EventArgs e)
    {
        DialogResult = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.Saved -= OnSaved;
        base.OnClosed(e);
    }
}