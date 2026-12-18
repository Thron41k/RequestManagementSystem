using RequestManagement.LabelPrinter.Models;

namespace RequestManagement.LabelPrinter.Services;

public interface ILabelPrintService
{
    void Print(IReadOnlyCollection<LabelQueueItem> items, int scalePercent);
}
