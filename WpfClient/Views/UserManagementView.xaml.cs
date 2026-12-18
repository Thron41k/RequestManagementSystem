using System.Windows;
using System.Windows.Controls;
using RequestManagement.WpfClient.ViewModels;

namespace RequestManagement.WpfClient.Views;

public partial class UserManagementView : UserControl
{
    private readonly UserManagementViewModel _viewModel;

    public UserManagementView(UserManagementViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = _viewModel;

        PasswordInput.PasswordChanged += OnPasswordChanged;
        _viewModel.PasswordCleared += OnPasswordCleared;
        Unloaded += OnUnloaded;
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        _viewModel.Password = PasswordInput.Password;
    }

    private void OnPasswordCleared(object? sender, EventArgs e)
    {
        PasswordInput.Clear();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        PasswordInput.PasswordChanged -= OnPasswordChanged;
        _viewModel.PasswordCleared -= OnPasswordCleared;
        Unloaded -= OnUnloaded;
    }
}
