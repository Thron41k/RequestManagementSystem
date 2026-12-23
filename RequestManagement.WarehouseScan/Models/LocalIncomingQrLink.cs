using SQLite;

namespace RequestManagement.WarehouseScan.Models;

[Table("IncomingQrLinks")]
public sealed class LocalIncomingQrLink
{
    [PrimaryKey]
    public int IncomingId { get; set; }

    [Indexed]
    public int NomenclatureId { get; set; }
}
