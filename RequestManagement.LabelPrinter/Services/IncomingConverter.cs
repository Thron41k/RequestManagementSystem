using System.Globalization;
using RequestManagement.Server.Controllers;
using CommonApplication = RequestManagement.Common.Models.Application;
using CommonEquipment = RequestManagement.Common.Models.Equipment;
using CommonDriver = RequestManagement.Common.Models.Driver;
using CommonWarehouse = RequestManagement.Common.Models.Warehouse;
using CommonIncoming = RequestManagement.Common.Models.Incoming;
using CommonNomenclature = RequestManagement.Common.Models.Nomenclature;
using CommonStock = RequestManagement.Common.Models.Stock;

namespace RequestManagement.LabelPrinter.Services;

internal static class IncomingConverter
{
    public static IReadOnlyList<CommonIncoming> FromGrpc(GetAllIncomingsResponse response)
    {
        var stocks = response.IncomingStock.ToDictionary(x => x.Id);
        var nomenclatures = response.IncomingNomenclature.ToDictionary(x => x.Id);
        var applications = response.IncomingApplication.ToDictionary(x => x.Id);
        var equipment = response.IncomingEquipment.ToDictionary(x => x.Id);
        var drivers = response.IncomingDriver.ToDictionary(x => x.Id);
        var warehouses = response.IncomingWarehouse.ToDictionary(x => x.Id);

        var result = new List<CommonIncoming>(response.Incoming.Count);
        foreach (var source in response.Incoming)
        {
            var incoming = new CommonIncoming
            {
                Id = source.Id,
                StockId = source.StockId,
                Quantity = (decimal)source.Quantity,
                Date = ParseDate(source.Date),
                Code = source.Code,
                DocType = source.DocType,
                ApplicationId = source.ApplicationId,
                InWarehouseId = source.InWarehouseId,
                ClientIssueId = Guid.TryParse(source.ClientIssueId, out var issueId) ? issueId : null
            };

            if (stocks.TryGetValue(source.StockId, out var stockSource))
            {
                var stock = new CommonStock
                {
                    Id = stockSource.Id,
                    WarehouseId = stockSource.WarehouseId,
                    InitialQuantity = (decimal)stockSource.InitialQuantity,
                    ReceivedQuantity = (decimal)stockSource.ReceivedQuantity,
                    ConsumedQuantity = (decimal)stockSource.ConsumedQuantity,
                    NomenclatureId = stockSource.NomenclatureId
                };

                if (warehouses.TryGetValue(stockSource.WarehouseId, out var stockWarehouse))
                    stock.Warehouse = MapWarehouse(stockWarehouse, drivers);

                if (nomenclatures.TryGetValue(stockSource.NomenclatureId, out var nomenclatureSource))
                {
                    stock.Nomenclature = new CommonNomenclature
                    {
                        Id = nomenclatureSource.Id,
                        Code = nomenclatureSource.Code,
                        Name = nomenclatureSource.Name,
                        Article = nomenclatureSource.Article,
                        UnitOfMeasure = nomenclatureSource.UnitOfMeasure
                    };
                }

                incoming.Stock = stock;
            }

            if (source.InWarehouseId > 0 && warehouses.TryGetValue(source.InWarehouseId, out var warehouseSource))
            {
                incoming.InWarehouse = MapWarehouse(warehouseSource, drivers);
            }

            if (source.ApplicationId > 0 &&
                applications.TryGetValue(source.ApplicationId, out var applicationSource))
            {
                var application = new CommonApplication
                {
                    Id = applicationSource.Id,
                    Number = applicationSource.Number,
                    Date = ParseDate(applicationSource.Date),
                    ResponsibleId = applicationSource.ResponsibleId,
                    EquipmentId = applicationSource.EquipmentId
                };

                if (applicationSource.ResponsibleId > 0 &&
                    drivers.TryGetValue(applicationSource.ResponsibleId, out var driverSource))
                {
                    application.Responsible = new CommonDriver
                    {
                        Id = driverSource.Id,
                        FullName = driverSource.FullName,
                        ShortName = driverSource.ShortName,
                        Position = driverSource.Position,
                        Code = driverSource.Code
                    };
                }

                if (applicationSource.EquipmentId > 0 &&
                    equipment.TryGetValue(applicationSource.EquipmentId, out var equipmentSource))
                {
                    application.Equipment = new CommonEquipment
                    {
                        Id = equipmentSource.Id,
                        Name = equipmentSource.Name,
                        ShortName = equipmentSource.ShortName,
                        StateNumber = equipmentSource.LicensePlate,
                        Code = equipmentSource.Code
                    };
                }

                incoming.Application = application;
            }

            result.Add(incoming);
        }

        return result;
    }

    private static CommonWarehouse MapWarehouse(IncomingWarehouse source, IReadOnlyDictionary<int, IncomingDriver> drivers)
    {
        var warehouse = new CommonWarehouse
        {
            Id = source.Id,
            Name = source.Name,
            Code = source.Code,
            FinanciallyResponsiblePersonId = source.FinanciallyResponsiblePersonId
        };

        if (source.FinanciallyResponsiblePersonId > 0 &&
            drivers.TryGetValue(source.FinanciallyResponsiblePersonId, out var driver))
        {
            warehouse.FinanciallyResponsiblePerson = new CommonDriver
            {
                Id = driver.Id,
                FullName = driver.FullName,
                ShortName = driver.ShortName,
                Position = driver.Position,
                Code = driver.Code
            };
        }

        return warehouse;
    }

    private static DateTime ParseDate(string value) =>
        DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out var current)
            ? current
            : DateTime.Parse(value, CultureInfo.InvariantCulture);
}
