using SQLite;

namespace RequestManagement.WarehouseScan.Models;

[Table("Equipment")]
public sealed class LocalEquipment
{
    [PrimaryKey]
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string LicensePlate { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public string ShortName { get; set; } = string.Empty;

    [Ignore]
    public string DisplayName =>
        string.IsNullOrWhiteSpace(LicensePlate)
            ? Name
            : $"{Name} ({LicensePlate})";

    public override string ToString() => DisplayName;
}
