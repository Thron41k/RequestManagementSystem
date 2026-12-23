using SQLite;

namespace RequestManagement.WarehouseScan.Models;

[Table("Stocks")]
public sealed class LocalStock
{
    [PrimaryKey]
    public int Id { get; set; }

    [Indexed]
    public int WarehouseId { get; set; }

    [Indexed]
    public int NomenclatureId { get; set; }

    public double InitialQuantity { get; set; }

    public double ReceivedQuantity { get; set; }

    public double ConsumedQuantity { get; set; }

    [Ignore]
    public double FinalQuantity => InitialQuantity + ReceivedQuantity - ConsumedQuantity;
}
