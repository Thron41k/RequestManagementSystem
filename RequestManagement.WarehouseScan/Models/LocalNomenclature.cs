using SQLite;

namespace RequestManagement.WarehouseScan.Models;

[Table("Nomenclatures")]
public sealed class LocalNomenclature
{
    [PrimaryKey]
    public int Id { get; set; }

    [Indexed]
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    [Indexed]
    public string Article { get; set; } = string.Empty;

    public string UnitOfMeasure { get; set; } = string.Empty;
}
