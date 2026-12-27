using System.Globalization;
using Grpc.Core;
using OneCOverlayClient.Services.Interfaces;
using RequestManagement.Common.Models;
using GrpcExpense = RequestManagement.Server.Controllers.Expense;
using ExpenseModel = RequestManagement.Common.Models.Expense;

namespace OneCOverlayClient.Services;

public sealed class GrpcWarehouseTransferService(
    IGrpcClientFactory clientFactory,
    AuthTokenStore tokenStore) : IWarehouseTransferService
{
    public async Task<IReadOnlyList<ExpenseModel>> GetTransfersAsync(
        int warehouseId,
        DateTime dateFrom,
        DateTime dateTo,
        CancellationToken cancellationToken = default)
    {
        if (warehouseId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(warehouseId));
        }

        if (dateFrom.Date > dateTo.Date)
        {
            throw new ArgumentException(
                "Начало периода не может быть позже его окончания.",
                nameof(dateFrom));
        }

        var headers = CreateAuthorizationHeaders();
        var response = await clientFactory.CreateExpenseClient()
            .GetWarehouseTransfersAsync(
                new RequestManagement.Server.Controllers.GetWarehouseTransfersRequest
                {
                    WarehouseId = warehouseId,
                    DateFrom = dateFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    DateTo = dateTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                },
                headers,
                cancellationToken: cancellationToken);

        return response.Expenses.Select(MapExpense).ToArray();
    }

    public async Task<bool> SaveDocumentNumberAsync(
        int warehouseId,
        IReadOnlyCollection<int> expenseIds,
        string documentNumber,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expenseIds);

        var ids = expenseIds
            .Where(id => id > 0)
            .Distinct()
            .ToArray();

        if (warehouseId <= 0 || ids.Length == 0)
        {
            return false;
        }

        var response = await clientFactory.CreateExpenseClient()
            .UpdateWarehouseTransferDocumentNumberAsync(
                new RequestManagement.Server.Controllers.UpdateWarehouseTransferDocumentNumberRequest
                {
                    WarehouseId = warehouseId,
                    ExpenseIds = { ids },
                    DocumentNumber = documentNumber?.Trim() ?? string.Empty
                },
                CreateAuthorizationHeaders(),
                cancellationToken: cancellationToken);

        return response.Success;
    }

    private Metadata CreateAuthorizationHeaders()
    {
        var headers = new Metadata();
        var token = tokenStore.GetToken();

        if (!string.IsNullOrWhiteSpace(token))
        {
            headers.Add("Authorization", $"Bearer {token}");
        }

        return headers;
    }

    private static ExpenseModel MapExpense(GrpcExpense source)
    {
        var stock = source.Stock;
        var nomenclature = stock.Nomenclature;
        var warehouse = stock.Warehouse;

        return new ExpenseModel
        {
            Id = source.Id,
            Code = source.Code,
            ClientIssueId = Guid.TryParse(source.ClientIssueId, out var issueId)
                ? issueId
                : null,
            StockId = stock.Id,
            DestinationWarehouse = source.DestinationWarehouse is { } destination
                ? new Warehouse
                {
                    Id = destination.Id,
                    Name = destination.Name,
                    Code = destination.Code
                }
                : null,
            Stock = new Stock
            {
                Id = stock.Id,
                WarehouseId = warehouse.Id,
                Warehouse = new Warehouse
                {
                    Id = warehouse.Id,
                    Name = warehouse.Name,
                    Code = warehouse.Code
                },
                NomenclatureId = nomenclature.Id,
                Nomenclature = new Nomenclature
                {
                    Id = nomenclature.Id,
                    Code = nomenclature.Code,
                    Name = nomenclature.Name,
                    Article = nomenclature.Article,
                    UnitOfMeasure = nomenclature.UnitOfMeasure
                },
                InitialQuantity = (decimal)stock.InitialQuantity,
                ReceivedQuantity = (decimal)stock.ReceivedQuantity,
                ConsumedQuantity = (decimal)stock.ConsumedQuantity
            },
            Quantity = (decimal)source.Quantity,
            EquipmentId = source.Equipment.Id,
            Equipment = new RequestManagement.Common.Models.Equipment
            {
                Id = source.Equipment.Id,
                Name = source.Equipment.Name,
                Code = source.Equipment.Code,
                StateNumber = source.Equipment.LicensePlate
            },
            DriverId = source.Driver.Id,
            Driver = new RequestManagement.Common.Models.Driver
            {
                Id = source.Driver.Id,
                FullName = source.Driver.FullName,
                ShortName = source.Driver.ShortName,
                Position = source.Driver.Position,
                Code = source.Driver.Code
            },
            DefectId = source.Defect.Id,
            Defect = new RequestManagement.Common.Models.Defect
            {
                Id = source.Defect.Id,
                Name = source.Defect.Name,
                DefectGroupId = source.Defect.DefectGroup.Id,
                DefectGroup = new RequestManagement.Common.Models.DefectGroup
                {
                    Id = source.Defect.DefectGroup.Id,
                    Name = source.Defect.DefectGroup.Name
                }
            },
            Date = DateTime.ParseExact(
                source.Date,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture),
            Term = source.Term
        };
    }
}
