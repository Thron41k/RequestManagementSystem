using System.Windows;
using System.Windows.Controls;
using OneCOverlayClient.ViewModels;

namespace OneCOverlayClient.Views;

public partial class WarehouseTransferView : UserControl
{
    public WarehouseTransferView(WarehouseTransferViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseWindowRequested += ViewModel_CloseWindowRequested;
    }

    private void ViewModel_CloseWindowRequested(object? sender, EventArgs e)
    {
        Window.GetWindow(this)?.Close();
    }
}
