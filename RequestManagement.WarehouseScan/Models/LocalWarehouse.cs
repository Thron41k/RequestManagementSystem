using SQLite;

namespace RequestManagement.WarehouseScan.Models;

[Table("Warehouses")]
public sealed class LocalWarehouse
{
    [PrimaryKey]
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public override string ToString() => Name;
}
