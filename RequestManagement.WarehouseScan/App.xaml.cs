using CommunityToolkit.Mvvm.DependencyInjection;
using RequestManagement.WarehouseScan.Views;

namespace RequestManagement.WarehouseScan;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var loginPage = Ioc.Default.GetRequiredService<LoginPage>();
        return new Window(loginPage);
    }
}
