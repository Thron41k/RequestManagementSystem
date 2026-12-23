using SQLite;

namespace RequestManagement.WarehouseScan.Models;

[Table("SyncState")]
public sealed class LocalSyncState
{
    [PrimaryKey]
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}
