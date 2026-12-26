using SQLite;

namespace RequestManagement.WarehouseScan.Models;

[Table("Drivers")]
public sealed class LocalDriver
{
    [PrimaryKey]
    public int Id { get; set; }

    public string FullName { get; set; } = string.Empty;

    public string ShortName { get; set; } = string.Empty;

    public string Position { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    [Ignore]
    public string DisplayName => FullName;

    public override string ToString() => DisplayName;
}
