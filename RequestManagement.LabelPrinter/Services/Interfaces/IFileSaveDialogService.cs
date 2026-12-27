namespace RequestManagement.LabelPrinter.Services.Interfaces;

public interface IFileSaveDialogService
{
    string? ShowSaveFileDialog(string defaultFileName, string filter);
}