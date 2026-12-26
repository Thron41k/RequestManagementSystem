using SQLite;

namespace RequestManagement.WarehouseScan.Models;

/// <summary>
/// A material issue created on the device and waiting to be uploaded.
/// All display fields are snapshotted so the record remains readable offline
/// even if a synchronized catalog item is later changed or removed.
/// </summary>
[Table("PendingIssues")]
public sealed class LocalIssue
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    /// <summary>
    /// Stable client-generated identity retained across edits and retries.
    /// </summary>
    public string ClientIssueId { get; set; } = Guid.NewGuid().ToString("D");

    [Indexed]
    public int NomenclatureId { get; set; }

    public string NomenclatureName { get; set; } = string.Empty;

    public string NomenclatureCode { get; set; } = string.Empty;

    public string NomenclatureArticle { get; set; } = string.Empty;

    public string UnitOfMeasure { get; set; } = string.Empty;

    public double Quantity { get; set; }

    [Indexed]
    public int SourceWarehouseId { get; set; }

    public string SourceWarehouseName { get; set; } = string.Empty;

    [Indexed]
    public int DestinationWarehouseId { get; set; }

    public string DestinationWarehouseName { get; set; } = string.Empty;

    public int? EquipmentId { get; set; }

    public string EquipmentName { get; set; } = string.Empty;

    public int? DriverId { get; set; }

    public string DriverName { get; set; } = string.Empty;

    public string CreatedAtUtc { get; set; } = string.Empty;

    public string UpdatedAtUtc { get; set; } = string.Empty;

    public string LastUploadError { get; set; } = string.Empty;

    [Ignore]
    public bool HasUploadError => !string.IsNullOrWhiteSpace(LastUploadError);

    [Ignore]
    public string UploadErrorDisplay =>
        HasUploadError ? $"Ошибка отправки: {LastUploadError}" : string.Empty;

    [Ignore]
    public string QuantityDisplay =>
        $"{Quantity:0.###} {UnitOfMeasure}".Trim();

    [Ignore]
    public string NomenclatureDetails =>
        string.Join(" · ", new[] { NomenclatureCode, NomenclatureArticle }
            .Where(value => !string.IsNullOrWhiteSpace(value)));

    [Ignore]
    public string RouteDisplay =>
        $"{SourceWarehouseName} → {DestinationWarehouseName}";

    [Ignore]
    public string AssignmentDisplay
    {
        get
        {
            var assignments = new List<string>(capacity: 2);

            if (!string.IsNullOrWhiteSpace(EquipmentName))
            {
                assignments.Add($"Техника: {EquipmentName}");
            }

            if (!string.IsNullOrWhiteSpace(DriverName))
            {
                assignments.Add($"Водитель: {DriverName}");
            }

            return assignments.Count == 0
                ? "Техника и водитель не указаны"
                : string.Join(" · ", assignments);
        }
    }

    [Ignore]
    public string CreatedAtDisplay =>
        DateTime.TryParse(CreatedAtUtc, out var createdAt)
            ? createdAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm")
            : string.Empty;
}
