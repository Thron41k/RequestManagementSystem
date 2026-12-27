using RequestManagement.LabelPrinter.Services.ExcelTemplate;

namespace RequestManagement.LabelPrinter.Services.Interfaces;

public interface IExcelTemplateWriter
{
    ExcelTemplateType TemplateType { get; }
    Type DataType { get; }
    byte[] FillTemplateTyped(object data);
}
public interface IExcelTemplateWriter<in T> : IExcelTemplateWriter
{
    byte[] FillTemplate(T data);
}