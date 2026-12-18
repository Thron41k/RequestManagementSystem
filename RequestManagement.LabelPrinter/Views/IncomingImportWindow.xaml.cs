using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using RequestManagement.LabelPrinter.ViewModels;

namespace RequestManagement.LabelPrinter.Views;

public partial class IncomingImportWindow : Window
{
    private readonly IncomingImportViewModel _viewModel;

    public IncomingImportWindow(IncomingImportViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    private void DocumentPathTextBox_OnPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        _viewModel.SelectDocumentPathCommand.Execute(null);
        e.Handled = true;
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is ButtonBase)
            {
                return true;
            }

            DependencyObject? parent = null;
            try
            {
                parent = VisualTreeHelper.GetParent(source);
            }
            catch (InvalidOperationException)
            {
                // Some template content is not part of the visual tree.
            }

            source = parent ?? LogicalTreeHelper.GetParent(source);
        }

        return false;
    }

    private void WarehouseTextBox_OnPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is ButtonBase)
        {
            return;
        }

        var picker = new WarehousePickerWindow(
            _viewModel.Warehouses,
            _viewModel.SelectedWarehouse)
        {
            Owner = this
        };

        if (picker.ShowDialog() == true && picker.SelectedWarehouse is not null)
        {
            _viewModel.SetSelectedWarehouse(picker.SelectedWarehouse);
        }

        e.Handled = true;
    }
}