using System.Windows;
using RequestManagement.WpfClient.ViewModels;

namespace RequestManagement.WpfClient.Views;

/// <summary>
/// Логика взаимодействия для NomenclatureView.xaml
/// </summary>
public partial class NomenclatureView
{
    private readonly bool _editMode;
    public NomenclatureView(NomenclatureViewModel viewModel,bool editMode)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseWindowRequested += ViewModel_CloseWindowRequested;
        _editMode = editMode;
    }
    private void ViewModel_CloseWindowRequested(object? sender, EventArgs e)
    {
        if(!_editMode) Window.GetWindow(this)?.Close(); // Закрываем окно, содержащее UserControl
    }

    private async void DeleteSelectedNomenclatures_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not NomenclatureViewModel viewModel)
        {
            return;
        }

        var selected = NomenclatureDataGrid.SelectedItems
            .OfType<RequestManagement.Common.Models.Nomenclature>()
            .Where(item => item.Id > 1)
            .ToArray();

        if (selected.Length == 0)
        {
            MessageBox.Show(
                "Сначала выделите одну или несколько позиций номенклатуры.",
                "Номенклатура не выбрана",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var preview = string.Join(
            Environment.NewLine,
            selected.Take(8).Select(item => $"• {item.Code} — {item.Name}"));

        if (selected.Length > 8)
        {
            preview += $"{Environment.NewLine}… и ещё {selected.Length - 8}";
        }

        var confirmation = MessageBox.Show(
            $"Удалить выбранные позиции номенклатуры: {selected.Length}?{Environment.NewLine}{Environment.NewLine}" +
            $"{preview}{Environment.NewLine}{Environment.NewLine}" +
            "Удаление будет выполнено одной операцией. Продолжить?",
            "Подтверждение удаления",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        if (sender is System.Windows.Controls.Button deleteButton)
        {
            deleteButton.IsEnabled = false;
        }

        try
        {
            var deletedCount = await viewModel.DeleteNomenclaturesAsync(selected);

            if (deletedCount == 0)
            {
                MessageBox.Show(
                    "Сервер не удалил ни одной позиции.",
                    "Удаление не выполнено",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            else if (deletedCount != selected.Length)
            {
                MessageBox.Show(
                    $"Удалено позиций: {deletedCount} из {selected.Length}.",
                    "Результат удаления",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            else
            {
                MessageBox.Show(
                    $"Успешно удалено позиций: {deletedCount}.",
                    "Удаление завершено",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                "Не удалось удалить выбранные позиции. Возможно, одна или несколько из них используются в документах. " +
                "Групповое удаление выполняется транзакционно, поэтому при ошибке список остаётся без изменений." +
                $"{Environment.NewLine}{Environment.NewLine}Подробности: {exception.GetBaseException().Message}",
                "Ошибка удаления",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            if (sender is System.Windows.Controls.Button button)
            {
                button.IsEnabled = true;
            }
        }
    }
}