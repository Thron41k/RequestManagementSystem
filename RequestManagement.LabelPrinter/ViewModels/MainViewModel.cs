using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.ViewModels;

public partial class MainViewModel(AuthTokenStore tokenStore) : ObservableObject
{
    public event EventHandler? LogoutRequested;

    [RelayCommand]
    private void Logout()
    {
        tokenStore.Clear();
        LogoutRequested?.Invoke(this, EventArgs.Empty);
    }
}