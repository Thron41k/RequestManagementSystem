using System.IO;
using System.Globalization;
using OfficeOpenXml;
using RequestManagement.Common.Models;
using WpfClient.Models;

namespace RequestManagement.LabelPrinter.Services;

public sealed class IncomingExcelReader
{
    private const int WarehouseRow = 12;
    private const int FirstDataRow = 13;
    private const int NameColumn = 1;
    private const int CodeColumn = 13;
    private const int ArticleColumn = 14;
    private const int UnitColumn = 15;
    private const int QuantityColumn = 16;

    static IncomingExcelReader()
    {
        ExcelPackage.License.SetNonCommercialPersonal("Thron41k");
    }

    public MaterialIncoming Read(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var file = new FileInfo(filePath);
        if (!file.Exists)
        {
            throw new FileNotFoundException("Файл Excel не найден.", filePath);
        }

        if (!string.Equals(file.Extension, ".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Поддерживаются только файлы формата .xlsx.");
        }

        using var package = new ExcelPackage(file);
        var worksheet = package.Workbook.Worksheets.FirstOrDefault();

        if (worksheet?.Dimension is null)
        {
            throw new InvalidDataException("В файле Excel отсутствует лист с данными.");
        }

        var warehouseName = GetCellText(worksheet, WarehouseRow, NameColumn);
        if (string.IsNullOrWhiteSpace(warehouseName))
        {
            throw new InvalidDataException(
                $"Не удалось определить склад: ожидается его наименование в ячейке A{WarehouseRow}.");
        }

        var result = new MaterialIncoming
        {
            WarehouseName = warehouseName,
            Items = []
        };

        MaterialIncomingItem? currentDocument = null;

        for (var row = FirstDataRow; row <= worksheet.Dimension.End.Row; row++)
        {
            var name = GetCellText(worksheet, row, NameColumn);
            var code = GetCellText(worksheet, row, CodeColumn);
            var article = GetCellText(worksheet, row, ArticleColumn);
            var unit = GetCellText(worksheet, row, UnitColumn);

            if (string.IsNullOrWhiteSpace(name) &&
                string.IsNullOrWhiteSpace(code) &&
                string.IsNullOrWhiteSpace(article) &&
                string.IsNullOrWhiteSpace(unit))
            {
                continue;
            }

            // In the existing 1C export, a document header has no nomenclature
            // code, article or unit; its details are stored in columns A:L.
            if (string.IsNullOrWhiteSpace(code) &&
                string.IsNullOrWhiteSpace(article) &&
                string.IsNullOrWhiteSpace(unit))
            {
                AddDocumentIfNotEmpty(result, currentDocument);
                currentDocument = CreateDocumentHeader(worksheet, row, name);
                continue;
            }

            if (currentDocument is null)
            {
                throw new InvalidDataException(
                    $"Строка {row}: найдена номенклатура до заголовка документа.");
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidDataException($"Строка {row}: не заполнено наименование номенклатуры.");
            }

            var quantityText = GetCellText(worksheet, row, QuantityColumn);
            if (!TryParseQuantity(quantityText, out var quantity))
            {
                throw new InvalidDataException(
                    $"Строка {row}: некорректное количество «{quantityText}».");
            }

            currentDocument.Items.Add(new MaterialStock
            {
                ItemName = name,
                Code = code,
                Article = article,
                Unit = unit,
                FinalBalance = quantity
            });
        }

        AddDocumentIfNotEmpty(result, currentDocument);

        var materialCount = result.Items.Sum(item => item.Items.Count);
        if (materialCount == 0)
        {
            throw new InvalidDataException("В файле не найдены строки номенклатуры для импорта.");
        }

        return result;
    }

    private static MaterialIncomingItem CreateDocumentHeader(
        ExcelWorksheet worksheet,
        int row,
        string registrator)
    {
        if (string.IsNullOrWhiteSpace(registrator))
        {
            throw new InvalidDataException($"Строка {row}: не удалось определить документ поступления.");
        }

        var tokens = SplitTokens(registrator);
        var registratorType = tokens[0];
        var documentIndex = string.Equals(
            registratorType,
            "Перемещение",
            StringComparison.OrdinalIgnoreCase) ? 4 : 2;

        if (tokens.Length <= documentIndex + 2)
        {
            throw new InvalidDataException(
                $"Строка {row}: не удалось разобрать номер и дату документа «{registrator}».");
        }

        var receiptOrder = ParseReference(
            GetCellText(worksheet, row, 8),
            numberIndex: 2,
            dateIndex: 4);
        var application = ParseReference(
            GetCellText(worksheet, row, 9),
            numberIndex: 3,
            dateIndex: 5);

        var senderName = GetCellText(worksheet, row, 4);
        if (string.IsNullOrWhiteSpace(senderName))
        {
            senderName = GetCellText(worksheet, row, 5);
        }

        return new MaterialIncomingItem
        {
            RegistratorType = registratorType,
            RegistratorNumber = tokens[documentIndex],
            RegistratorDate = tokens[documentIndex + 2],
            InWarehouseName = senderName,
            InWarehouseCode = GetCellText(worksheet, row, 7),
            ReceiptOrderNumber = receiptOrder.Number,
            ReceiptOrderDate = receiptOrder.Date,
            ApplicationNumber = application.Number,
            ApplicationDate = application.Date,
            ApplicationResponsibleName = GetCellText(worksheet, row, 10),
            ApplicationEquipmentName = GetCellText(worksheet, row, 11),
            ApplicationEquipmentCode = GetCellText(worksheet, row, 12),
            Items = []
        };
    }

    private static (string Number, string Date) ParseReference(
        string value,
        int numberIndex,
        int dateIndex)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return (string.Empty, string.Empty);
        }

        var tokens = SplitTokens(value);
        return (
            tokens.Length > numberIndex ? tokens[numberIndex] : string.Empty,
            tokens.Length > dateIndex ? tokens[dateIndex] : string.Empty);
    }

    private static string[] SplitTokens(string value) =>
        value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string GetCellText(ExcelWorksheet worksheet, int row, int column) =>
        worksheet.Cells[row, column].Text?.Trim() ?? string.Empty;

    private static bool TryParseQuantity(string value, out double quantity)
    {
        const NumberStyles styles = NumberStyles.Number | NumberStyles.AllowExponent;

        return double.TryParse(value, styles, CultureInfo.CurrentCulture, out quantity) ||
               double.TryParse(value, styles, CultureInfo.InvariantCulture, out quantity);
    }

    private static void AddDocumentIfNotEmpty(
        MaterialIncoming target,
        MaterialIncomingItem? document)
    {
        if (document is not null && document.Items.Count > 0)
        {
            target.Items.Add(document);
        }
    }
}