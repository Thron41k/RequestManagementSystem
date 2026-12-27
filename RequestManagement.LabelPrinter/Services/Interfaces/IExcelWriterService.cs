using RequestManagement.LabelPrinter.Services.ExcelTemplate;

namespace RequestManagement.LabelPrinter.Services.Interfaces;

public interface IExcelWriterService
{
    byte[] Export<T>(ExcelTemplateType type, T data);
    void ExportAndSave<T>(ExcelTemplateType type, T data, string suggestedFileName);
    void ExportAndPrint<T>(ExcelTemplateType type, T data);
}