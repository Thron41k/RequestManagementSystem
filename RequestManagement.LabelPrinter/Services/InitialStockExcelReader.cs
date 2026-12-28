using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
using OfficeOpenXml;
using WpfClient.Models;

namespace RequestManagement.LabelPrinter.Services;

public sealed record InitialStockDocument(
    string WarehouseName,
    DateTime Date,
    IReadOnlyList<MaterialStock> Materials);

/// <summary>
/// Reads and strictly validates the 1C "Ведомость по материалам на складах" report.
/// No partial result is returned: every data row and the report total are validated
/// before the caller can send anything to the server.
/// </summary>
public sealed class InitialStockExcelReader
{
    private const int ReportTitleRow = 2;
    private const int PeriodRow = 4;
    private const int WarehouseFilterRow = 5;
    private const int HeaderRow = 7;
    private const int HeaderDetailsRow = 8;
    private const int NomenclatureRow = 9;
    private const int WarehouseSummaryRow = 10;
    private const int FirstDataRow = 11;

    private const int NameColumn = 1;
    private const int CodeColumn = 6;
    private const int ArticleColumn = 7;
    private const int UnitColumn = 8;
    private const int BalanceColumn = 9;
    private const int ExpectedLastColumn = 9;

    private const string ReportTitle = "Ведомость по материалам на складах";

    private static readonly string[] SupportedDateFormats =
    [
        "dd.MM.yyyy",
        "d.MM.yyyy",
        "dd.M.yyyy",
        "d.M.yyyy"
    ];

    private static readonly Regex PeriodPattern = new(
        @"^Период:\s*(?<from>\d{1,2}\.\d{1,2}\.\d{4})\s*-\s*(?<to>\d{1,2}\.\d{1,2}\.\d{4})$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex WarehouseFilterPattern = new(
        "^Склад\\s+Равно\\s+\"(?<warehouse>[^\"]+)\"$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    static InitialStockExcelReader()
    {
        ExcelPackage.License.SetNonCommercialPersonal("Thron41k");
    }

    public InitialStockDocument Read(string filePath)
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
        if (package.Workbook.Worksheets.Count != 1)
        {
            throw new InvalidDataException(
                $"Ожидается один лист с отчётом 1С. Найдено листов: {package.Workbook.Worksheets.Count}.");
        }

        var worksheet = package.Workbook.Worksheets[0];
        if (worksheet?.Dimension is null)
        {
            throw new InvalidDataException("В файле Excel отсутствует лист с данными.");
        }

        if (worksheet.Dimension.End.Column != ExpectedLastColumn)
        {
            throw new InvalidDataException(
                $"Неверная структура отчёта: ожидаются данные в столбцах A:I, обнаружен последний столбец {worksheet.Dimension.End.Address}.");
        }

        ValidateFixedHeaders(worksheet);

        var period = ParsePeriod(GetCellText(worksheet, PeriodRow, 3));
        var warehouseName = ParseWarehouse(
            GetCellText(worksheet, WarehouseFilterRow, 3),
            GetCellText(worksheet, WarehouseSummaryRow, NameColumn));

        var reportTotal = ReadRequiredDecimal(
            worksheet.Cells[WarehouseSummaryRow, BalanceColumn],
            WarehouseSummaryRow,
            "общий остаток склада");

        var lastDataRow = FindLastNonEmptyRow(worksheet);
        if (lastDataRow < FirstDataRow)
        {
            throw new InvalidDataException("В отчёте отсутствуют строки с начальными остатками.");
        }

        var materials = new List<MaterialStock>(lastDataRow - FirstDataRow + 1);
        var codeRows = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        decimal calculatedTotal = 0m;

        for (var row = FirstDataRow; row <= lastDataRow; row++)
        {
            ValidateDataRowShape(worksheet, row);

            var name = GetCellText(worksheet, row, NameColumn);
            var code = GetCellText(worksheet, row, CodeColumn);
            var article = GetCellText(worksheet, row, ArticleColumn);
            var unit = GetCellText(worksheet, row, UnitColumn);

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidDataException($"Строка {row}: не заполнено наименование номенклатуры.");
            }

            if (string.IsNullOrWhiteSpace(code))
            {
                throw new InvalidDataException($"Строка {row}: не заполнен код номенклатуры.");
            }

            if (string.IsNullOrWhiteSpace(unit))
            {
                throw new InvalidDataException($"Строка {row}: не заполнена единица измерения.");
            }

            if (codeRows.TryGetValue(code, out var firstCodeRow))
            {
                throw new InvalidDataException(
                    $"Строка {row}: код «{code}» повторяется. Первое вхождение — строка {firstCodeRow}.");
            }

            codeRows.Add(code, row);

            var balance = ReadRequiredDecimal(
                worksheet.Cells[row, BalanceColumn],
                row,
                "конечный остаток");

            if (balance < 0)
            {
                throw new InvalidDataException(
                    $"Строка {row}: остаток не может быть отрицательным ({balance}).");
            }

            calculatedTotal += balance;

            materials.Add(new MaterialStock
            {
                ItemName = name,
                Code = code,
                Article = article,
                Unit = unit,
                FinalBalance = (double)balance
            });
        }

        if (materials.Count == 0)
        {
            throw new InvalidDataException("В отчёте не найдены позиции номенклатуры.");
        }

        if (Math.Abs(calculatedTotal - reportTotal) > 0.0001m)
        {
            throw new InvalidDataException(
                $"Контрольная сумма остатков не совпадает. В строках: {calculatedTotal}; в отчёте: {reportTotal}.");
        }

        return new InitialStockDocument(warehouseName, period.To, materials);
    }

    private static void ValidateFixedHeaders(ExcelWorksheet worksheet)
    {
        ValidateCell(worksheet, ReportTitleRow, NameColumn, ReportTitle);
        ValidateCell(worksheet, HeaderRow, NameColumn, "Склад");
        ValidateCell(worksheet, HeaderRow, CodeColumn, "Код");
        ValidateCell(worksheet, HeaderRow, ArticleColumn, "Артикул");
        ValidateCell(worksheet, HeaderRow, UnitColumn, "Ед.изм.");
        ValidateCell(worksheet, HeaderRow, BalanceColumn, "Конечный остаток");
        ValidateCell(worksheet, HeaderDetailsRow, CodeColumn, "Номенклатура.Код");
        ValidateCell(worksheet, HeaderDetailsRow, ArticleColumn, "Номенклатура.Артикул");
        ValidateCell(worksheet, HeaderDetailsRow, UnitColumn, "Номенклатура.Единица");
        ValidateCell(worksheet, NomenclatureRow, NameColumn, "Номенклатура");
        ValidateNoFormula(worksheet, PeriodRow, 3);
        ValidateNoFormula(worksheet, WarehouseFilterRow, 3);
        ValidateNoFormula(worksheet, WarehouseSummaryRow, NameColumn);
    }

    private static void ValidateNoFormula(ExcelWorksheet worksheet, int row, int column)
    {
        if (!string.IsNullOrWhiteSpace(worksheet.Cells[row, column].Formula))
        {
            throw new InvalidDataException(
                $"Ячейка {worksheet.Cells[row, column].Address} не должна содержать формулу.");
        }
    }

    private static void ValidateCell(
        ExcelWorksheet worksheet,
        int row,
        int column,
        string expected)
    {
        var actual = GetCellText(worksheet, row, column);
        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
        {
            var address = worksheet.Cells[row, column].Address;
            throw new InvalidDataException(
                $"Неверный формат отчёта 1С: ячейка {address} должна содержать «{expected}», получено «{actual}».");
        }

        if (!string.IsNullOrWhiteSpace(worksheet.Cells[row, column].Formula))
        {
            throw new InvalidDataException(
                $"Ячейка {worksheet.Cells[row, column].Address} не должна содержать формулу.");
        }
    }

    private static (DateTime From, DateTime To) ParsePeriod(string value)
    {
        var match = PeriodPattern.Match(value);
        if (!match.Success)
        {
            throw new InvalidDataException(
                $"Не удалось прочитать период отчёта в ячейке C{PeriodRow}. Ожидается формат «Период: дд.мм.гггг - дд.мм.гггг».");
        }

        if (!DateTime.TryParseExact(
                match.Groups["from"].Value,
                SupportedDateFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var fromDate) ||
            !DateTime.TryParseExact(
                match.Groups["to"].Value,
                SupportedDateFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var toDate))
        {
            throw new InvalidDataException(
                $"В ячейке C{PeriodRow} указана некорректная дата периода.");
        }

        if (fromDate > toDate)
        {
            throw new InvalidDataException(
                $"В ячейке C{PeriodRow} начало периода позже его окончания.");
        }

        return (fromDate.Date, toDate.Date);
    }

    private static string ParseWarehouse(string filter, string summaryName)
    {
        var match = WarehouseFilterPattern.Match(filter);
        if (!match.Success)
        {
            throw new InvalidDataException(
                $"Не удалось определить склад по фильтру в ячейке C{WarehouseFilterRow}. " +
                "Ожидается условие «Склад Равно \"Наименование склада\"».");
        }

        var filterName = match.Groups["warehouse"].Value.Trim();
        var warehouseName = summaryName.Trim();

        if (string.IsNullOrWhiteSpace(warehouseName))
        {
            throw new InvalidDataException(
                $"Не заполнено наименование склада в ячейке A{WarehouseSummaryRow}.");
        }

        if (!string.Equals(filterName, warehouseName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Склад в фильтре отчёта («{filterName}») не совпадает со складом в строке отчёта («{warehouseName}»).");
        }

        return warehouseName;
    }

    private static int FindLastNonEmptyRow(ExcelWorksheet worksheet)
    {
        var lastRow = worksheet.Dimension!.End.Row;

        while (lastRow >= FirstDataRow && IsEmptyDataRow(worksheet, lastRow))
        {
            lastRow--;
        }

        return lastRow;
    }

    private static bool IsEmptyDataRow(ExcelWorksheet worksheet, int row)
    {
        for (var column = 1; column <= ExpectedLastColumn; column++)
        {
            var cell = worksheet.Cells[row, column];
            if (!string.IsNullOrWhiteSpace(cell.Text) ||
                !string.IsNullOrWhiteSpace(cell.Formula))
            {
                return false;
            }
        }

        return true;
    }

    private static void ValidateDataRowShape(ExcelWorksheet worksheet, int row)
    {
        if (IsEmptyDataRow(worksheet, row))
        {
            throw new InvalidDataException(
                $"Строка {row}: обнаружена пустая строка внутри списка номенклатуры.");
        }

        for (var column = 2; column <= 5; column++)
        {
            if (!string.IsNullOrWhiteSpace(GetCellText(worksheet, row, column)))
            {
                throw new InvalidDataException(
                    $"Строка {row}: обнаружено значение в неожиданном столбце {worksheet.Cells[row, column].Address}.");
            }
        }

        for (var column = 1; column <= ExpectedLastColumn; column++)
        {
            if (!string.IsNullOrWhiteSpace(worksheet.Cells[row, column].Formula))
            {
                throw new InvalidDataException(
                    $"Строка {row}: формулы не поддерживаются ({worksheet.Cells[row, column].Address}).");
            }
        }
    }

    private static decimal ReadRequiredDecimal(ExcelRange cell, int row, string fieldName)
    {
        if (TryReadDecimal(cell, out var value))
        {
            return value;
        }

        var rawValue = cell.Text?.Trim() ?? string.Empty;
        throw new InvalidDataException(
            $"Строка {row}: поле «{fieldName}» содержит некорректное число «{rawValue}».");
    }

    private static bool TryReadDecimal(ExcelRange cell, out decimal value)
    {
        value = 0m;

        if (!string.IsNullOrWhiteSpace(cell.Formula))
        {
            return false;
        }

        if (cell.Value is decimal decimalValue)
        {
            value = decimalValue;
            return true;
        }

        if (cell.Value is double doubleValue)
        {
            return double.IsFinite(doubleValue) &&
                   decimal.TryParse(
                       doubleValue.ToString("R", CultureInfo.InvariantCulture),
                       NumberStyles.Float,
                       CultureInfo.InvariantCulture,
                       out value);
        }

        if (cell.Value is float floatValue)
        {
            return float.IsFinite(floatValue) &&
                   decimal.TryParse(
                       floatValue.ToString("R", CultureInfo.InvariantCulture),
                       NumberStyles.Float,
                       CultureInfo.InvariantCulture,
                       out value);
        }

        var text = cell.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        const NumberStyles styles = NumberStyles.Number | NumberStyles.AllowExponent;

        return decimal.TryParse(
                   text,
                   styles,
                   CultureInfo.GetCultureInfo("ru-RU"),
                   out value) ||
               decimal.TryParse(
                   text,
                   styles,
                   CultureInfo.InvariantCulture,
                   out value);
    }

    private static string GetCellText(ExcelWorksheet worksheet, int row, int column) =>
        worksheet.Cells[row, column].Text?.Trim() ?? string.Empty;
}
