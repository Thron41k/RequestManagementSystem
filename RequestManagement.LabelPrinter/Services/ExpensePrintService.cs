using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using RequestManagement.LabelPrinter.Models;

namespace RequestManagement.LabelPrinter.Services;

public sealed class ExpensePrintService
{
    public void Print(IReadOnlyCollection<ExpenseListItem> expenses)
    {
        ArgumentNullException.ThrowIfNull(expenses);
        if (expenses.Count == 0)
        {
            throw new InvalidOperationException("Не выбраны расходы для печати.");
        }

        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var document = CreateDocument(expenses);
        document.PageWidth = dialog.PrintableAreaWidth;
        document.PageHeight = dialog.PrintableAreaHeight;
        document.PagePadding = new Thickness(28);
        document.ColumnWidth = dialog.PrintableAreaWidth - 56;

        var paginator = ((IDocumentPaginatorSource)document).DocumentPaginator;
        paginator.PageSize = new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
        dialog.PrintDocument(paginator, "Расходы");
    }

    private static FlowDocument CreateDocument(IEnumerable<ExpenseListItem> expenses)
    {
        var document = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 9,
            PagePadding = new Thickness(28),
            ColumnWidth = double.PositiveInfinity
        };

        document.Blocks.Add(new Paragraph(new Run("Расходы"))
        {
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 12)
        });

        var table = new Table
        {
            CellSpacing = 0,
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(0.5)
        };

        var widths = new[] { 1.1d, 3.8d, 1.8d, 0.8d, 1.1d, 1.5d, 2.4d, 2.4d };
        foreach (var width in widths)
        {
            table.Columns.Add(new TableColumn
            {
                Width = new GridLength(width, GridUnitType.Star)
            });
        }

        var header = new TableRow();
        foreach (var title in new[] { "Дата", "Наименование", "Артикул", "Ед.", "Количество", "Гос. номер", "Водитель", "Дефект" })
        {
            header.Cells.Add(CreateCell(title, true));
        }

        var headerGroup = new TableRowGroup();
        headerGroup.Rows.Add(header);
        table.RowGroups.Add(headerGroup);

        var rows = new TableRowGroup();
        foreach (var item in expenses.OrderBy(item => item.Date))
        {
            var row = new TableRow();
            foreach (var value in new[]
            {
                item.Date.ToString("dd.MM.yyyy"),
                item.NomenclatureName,
                item.NomenclatureArticle,
                item.UnitOfMeasure,
                item.Quantity.ToString("0.###"),
                item.EquipmentStateNumber,
                item.DriverName,
                item.DefectName
            })
            {
                row.Cells.Add(CreateCell(value, false));
            }

            rows.Rows.Add(row);
        }

        table.RowGroups.Add(rows);
        document.Blocks.Add(table);
        return document;
    }

    private static TableCell CreateCell(string value, bool isHeader)
    {
        return new TableCell(new Paragraph(new Run(value)))
        {
            Padding = new Thickness(4),
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(0.5),
            Background = isHeader ? Brushes.LightGray : Brushes.White,
            FontWeight = isHeader ? FontWeights.SemiBold : FontWeights.Normal
        };
    }
}