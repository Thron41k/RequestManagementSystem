using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using RequestManagement.LabelPrinter.Controls;
using RequestManagement.LabelPrinter.Models;
using RequestManagement.LabelPrinter.Views;

namespace RequestManagement.LabelPrinter.Services;

public sealed class LabelPrintService : ILabelPrintService
{
    public void Print(IReadOnlyCollection<LabelQueueItem> items, int scalePercent)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (scalePercent is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(scalePercent),
                "Масштаб печати должен находиться в диапазоне от 1 до 100%.");
        }

        var labels = items
            .Where(item => item.IsSelected && item.Copies > 0)
            .SelectMany(item => Enumerable.Repeat(item, item.Copies))
            .ToList();

        if (labels.Count == 0)
        {
            return;
        }

        var printDialog = new PrintDialog();
        if (printDialog.ShowDialog() != true)
        {
            return;
        }

        const double pageWidth = 794;
        const double pageHeight = 1123;
        const double margin = 20;
        const int baseRows = 5;
        const int baseColumns = 2;

        var labelWidth = (pageWidth - 2 * margin) / baseColumns;
        var labelHeight = (pageHeight - 2 * margin) / baseRows;
        var scaledWidth = labelWidth * scalePercent / 100d;
        var scaledHeight = labelHeight * scalePercent / 100d;

        var rows = Math.Max(1, (int)Math.Floor((pageHeight - 2 * margin) / scaledHeight));
        var columns = Math.Max(1, (int)Math.Floor((pageWidth - 2 * margin) / scaledWidth));
        var labelsPerPage = checked(rows * columns);

        var document = new FixedDocument
        {
            DocumentPaginator = { PageSize = new Size(pageWidth, pageHeight) }
        };

        for (var offset = 0; offset < labels.Count; offset += labelsPerPage)
        {
            var pageLabels = labels.Skip(offset).Take(labelsPerPage).ToList();
            var fixedPage = new FixedPage { Width = pageWidth, Height = pageHeight };
            var grid = new UniformGrid
            {
                Rows = rows,
                Columns = columns,
                Margin = new Thickness(margin)
            };

            foreach (var item in pageLabels)
            {
                var template = new LabelTemplateView { DataContext = item };
                template.Measure(new Size(600, 340));
                template.Arrange(new Rect(0, 0, 600, 340));
                template.UpdateLayout();

                foreach (var textBlock in FindVisualChildren<AutoSizedTextBlock>(template))
                {
                    textBlock.Adjust();
                }

                grid.Children.Add(new Viewbox
                {
                    Width = scaledWidth,
                    Height = scaledHeight,
                    Stretch = Stretch.Fill,
                    Child = template
                });
            }

            FixedPage.SetLeft(grid, 0);
            FixedPage.SetTop(grid, 0);
            fixedPage.Children.Add(grid);
            fixedPage.Measure(new Size(pageWidth, pageHeight));
            fixedPage.Arrange(new Rect(0, 0, pageWidth, pageHeight));
            fixedPage.UpdateLayout();

            var pageContent = new PageContent();
            ((IAddChild)pageContent).AddChild(fixedPage);
            document.Pages.Add(pageContent);
        }

        printDialog.PrintDocument(document.DocumentPaginator, "Печать этикеток");
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T typedChild)
            {
                yield return typedChild;
            }

            foreach (var descendant in FindVisualChildren<T>(child))
            {
                yield return descendant;
            }
        }
    }
}
