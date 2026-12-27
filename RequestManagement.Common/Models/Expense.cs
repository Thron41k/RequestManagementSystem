using RequestManagement.Common.Models.Interfaces;
using System.ComponentModel.DataAnnotations.Schema;

namespace RequestManagement.Common.Models
{
    public class Expense : IEntity
    {
        [NotMapped] public bool IsSelected { get; set; }
        [NotMapped] public Warehouse? DestinationWarehouse { get; set; }
        public int Id { get; set; }
        public string? Code { get; set; } = string.Empty;
        public Guid? ClientIssueId { get; set; }
        public int StockId { get; set; }
        public Stock Stock { get; set; } = null!;
        public decimal Quantity { get; set; }
        public int? Term { get; set; }
        public int EquipmentId { get; set; }
        public Equipment Equipment { get; set; } = null!;
        public int DriverId { get; set; }
        public Driver Driver { get; set; } = null!;
        public int DefectId { get; set; }
        public Defect Defect { get; set; } = null!;
        public DateTime Date { get; set; }
    }
}
