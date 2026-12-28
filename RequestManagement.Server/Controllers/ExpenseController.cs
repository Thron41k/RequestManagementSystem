using Grpc.Core;
using System.Globalization;
using Microsoft.Extensions.Configuration.UserSecrets;
using RequestManagement.Common.Interfaces;
using System.Security.Claims;
using RequestManagement.Common.Utilities;
using RequestManagement.Server.Services;

namespace RequestManagement.Server.Controllers;

public class ExpenseController(
    IExpenseService expenseService,
    IWarehouseTransferService warehouseTransferService,
    IExpenseDocumentService expenseDocumentService,
    ILogger<ExpenseController> logger) : ExpenseService.ExpenseServiceBase
{
    private readonly IExpenseService _expenseService = expenseService ?? throw new ArgumentNullException(nameof(expenseService));
    private readonly IWarehouseTransferService _warehouseTransferService =
        warehouseTransferService ?? throw new ArgumentNullException(nameof(warehouseTransferService));
    private readonly IExpenseDocumentService _expenseDocumentService =
        expenseDocumentService ?? throw new ArgumentNullException(nameof(expenseDocumentService));
    private readonly ILogger<ExpenseController> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public override async Task<GetNomenclatureMapingResponse> GetNomenclatureMaping(
        GetNomenclatureMapingRequest request, ServerCallContext context)
    {
        var user = context.GetHttpContext().User;
        if (user.Identity is { IsAuthenticated: false })
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "User is not authenticated"));
        }

        var value = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var response = new GetNomenclatureMapingResponse();
        if (value != null)
        {
            var userId = int.Parse(value);
            var mapping = await _expenseService.GetLastNomenclatureDefectMappingAsync(userId, request.NomenclatureId);
            if (mapping != null)
            {
                response.Term = mapping.Term;
                response.Defect = new ExpenseDefect
                {
                    Id = mapping.Defect.Id,
                    Name = mapping.Defect.Name,
                };
            }
        }
        return response;
    }

    public override async Task<GetLastSelectionResponse> GetLastSelection(GetLastSelectionRequest request,
        ServerCallContext context)
    {
        var user = context.GetHttpContext().User;
        if (user.Identity is { IsAuthenticated: false })
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "User is not authenticated"));
        }

        var value = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var response = new GetLastSelectionResponse();
        if (value != null)
        {
            var userId = int.Parse(value);
            var lastSelection = await _expenseService.GetUserLastSelectionAsync(userId);
            if (lastSelection != null)
            {
                if (lastSelection is { DriverId: not null, Driver: not null })
                    response.Driver = new ExpenseDriver
                    {
                        Id = lastSelection.Driver.Id,
                        FullName = lastSelection.Driver.FullName,
                        ShortName = lastSelection.Driver.ShortName,
                        Position = lastSelection.Driver.Position
                    };
                if (lastSelection is { EquipmentId: not null, Equipment: not null })
                    response.Equipment = new ExpenseEquipment
                    {
                        Id = lastSelection.Equipment.Id,
                        Name = lastSelection.Equipment.Name,
                        LicensePlate = lastSelection.Equipment.StateNumber
                    };
            }
            var mapping = await _expenseService.GetLastNomenclatureDefectMappingAsync(userId, request.NomenclatureId);
            if (mapping != null)
            {
                response.Term = mapping.Term;
                response.Defect = new ExpenseDefect
                {
                    Id = mapping.Defect.Id,
                    Name = mapping.Defect.Name,
                };
            }
        }
        return response;
    }

    public override async Task<GetAllExpensesResponse> GetAllExpenses(GetAllExpensesRequest request, ServerCallContext context)
    {
        var user = context.GetHttpContext().User;
        if (user.Identity is { IsAuthenticated: false })
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "User is not authenticated"));
        }

        _logger.LogInformation("Getting all expenses");

        var expenseList = await _expenseService.GetAllExpensesAsync(request.Filter, request.WarehouseId, request.EquipmentId, request.DriverId, request.DefectId, request.FromDate, request.ToDate);
        var response = new GetAllExpensesResponse();
        response.Expenses.AddRange(expenseList.Select(e => new Expense
        {
            Id = e.Id,
            Code = e.Code,
            ClientIssueId = e.ClientIssueId?.ToString() ?? string.Empty,
            Term = e.Term ?? 0,
            Stock = new ExpenseStock
            {
                Id = e.StockId,
                Warehouse = new ExpenseWarehouse
                {
                    Id = e.Stock.Warehouse.Id,
                    Name = e.Stock.Warehouse.Name,
                },
                Nomenclature = new ExpenseNomenclature
                {
                    Id = e.Stock.Nomenclature.Id,
                    Name = e.Stock.Nomenclature.Name,
                    Code = e.Stock.Nomenclature.Code,
                    UnitOfMeasure = e.Stock.Nomenclature.UnitOfMeasure,
                    Article = e.Stock.Nomenclature.Article
                },
                InitialQuantity = (double)e.Stock.InitialQuantity,
                ReceivedQuantity = (double)e.Stock.ReceivedQuantity,
                ConsumedQuantity = (double)e.Stock.ConsumedQuantity
            },
            Quantity = (double)e.Quantity,
            Equipment = new ExpenseEquipment
            {
                Id = e.Equipment.Id,
                Name = e.Equipment.Name,
                Code = e.Equipment.Code,
                LicensePlate = e.Equipment.StateNumber
            },
            Driver = new ExpenseDriver
            {
                Id = e.Driver.Id,
                Code = e.Driver.Code,
                FullName = e.Driver.FullName,
                ShortName = e.Driver.ShortName,
                Position = e.Driver.Position
            },
            Defect = new ExpenseDefect
            {
                Id = e.Defect.Id,
                Name = e.Defect.Name,
                DefectGroup = new ExpenseDefectGroup
                {
                    Id = e.Defect.DefectGroupId,
                    Name = e.Defect.DefectGroup.Name
                }
            },
            Date = e.Date.ToString("dd.MM.yyyy")
        }));

        return response;
    }

    public override async Task<GetAllExpensesResponse> GetAllExpensesForMiU(GetAllExpensesForMiURequest request,
        ServerCallContext context)
    {
        var user = context.GetHttpContext().User;
        if (user.Identity is { IsAuthenticated: false })
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "User is not authenticated"));
        }
        var expenseList = await _expenseService.GetAllExpensesForMiUAsync(request.WarehouseId, request.FromDate, request.ToDate);
        var response = new GetAllExpensesResponse();
        response.Expenses.AddRange(expenseList.Select(e => new Expense
        {
            Id = e.Id,
            Code = e.Code,
            ClientIssueId = e.ClientIssueId?.ToString() ?? string.Empty,
            Term = e.Term ?? 0,
            Stock = new ExpenseStock
            {
                Id = e.StockId,
                Warehouse = new ExpenseWarehouse
                {
                    Id = e.Stock.Warehouse.Id,
                    Name = e.Stock.Warehouse.Name,
                },
                Nomenclature = new ExpenseNomenclature
                {
                    Id = e.Stock.Nomenclature.Id,
                    Name = e.Stock.Nomenclature.Name,
                    Code = e.Stock.Nomenclature.Code,
                    UnitOfMeasure = e.Stock.Nomenclature.UnitOfMeasure,
                    Article = e.Stock.Nomenclature.Article
                },
                InitialQuantity = (double)e.Stock.InitialQuantity,
                ReceivedQuantity = (double)e.Stock.ReceivedQuantity,
                ConsumedQuantity = (double)e.Stock.ConsumedQuantity
            },
            Quantity = (double)e.Quantity,
            Equipment = new ExpenseEquipment
            {
                Id = e.Equipment.Id,
                Name = e.Equipment.Name,
                Code = e.Equipment.Code,
                LicensePlate = e.Equipment.StateNumber
            },
            Driver = new ExpenseDriver
            {
                Id = e.Driver.Id,
                Code = e.Driver.Code,
                FullName = e.Driver.FullName,
                ShortName = e.Driver.ShortName,
                Position = e.Driver.Position
            },
            Defect = new ExpenseDefect
            {
                Id = e.Defect.Id,
                Name = e.Defect.Name,
                DefectGroup = new ExpenseDefectGroup
                {
                    Id = e.Defect.DefectGroupId,
                    Name = e.Defect.DefectGroup.Name
                }
            },
            Date = e.Date.ToString("dd.MM.yyyy")
        }));

        return response;
    }

    public override async Task<GetAllExpensesResponse> GetWarehouseTransfers(
        GetWarehouseTransfersRequest request,
        ServerCallContext context)
    {
        EnsureAuthenticated(context);

        if (request.WarehouseId <= 0 ||
            !TryParseIsoDate(request.DateFrom, out var dateFrom) ||
            !TryParseIsoDate(request.DateTo, out var dateTo) ||
            dateFrom > dateTo)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Укажите склад и корректный период в формате yyyy-MM-dd."));
        }

        var transfers = await _warehouseTransferService.GetTransfersAsync(
            request.WarehouseId,
            dateFrom,
            dateTo,
            context.CancellationToken);

        var response = new GetAllExpensesResponse();
        response.Expenses.AddRange(transfers.Select(ToGrpcWarehouseTransfer));
        return response;
    }

    public override async Task<UpdateWarehouseTransferDocumentNumberResponse>
        UpdateWarehouseTransferDocumentNumber(
            UpdateWarehouseTransferDocumentNumberRequest request,
            ServerCallContext context)
    {
        EnsureAuthenticated(context);

        if (request.WarehouseId <= 0 || request.ExpenseIds.Count == 0)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Не указан склад или не выбраны строки перемещения."));
        }

        try
        {
            var success = await _warehouseTransferService.UpdateDocumentNumberAsync(
                request.WarehouseId,
                request.ExpenseIds,
                request.DocumentNumber,
                context.CancellationToken);

            return new UpdateWarehouseTransferDocumentNumberResponse { Success = success };
        }
        catch (InvalidOperationException exception)
        {
            throw new RpcException(new Status(StatusCode.FailedPrecondition, exception.Message));
        }
    }

    public override async Task<UpdateExpenseDocumentHeaderResponse> UpdateExpenseDocumentHeader(
        UpdateExpenseDocumentHeaderRequest request,
        ServerCallContext context)
    {
        EnsureAuthenticated(context);

        if (request.ExpenseIds.Count == 0 ||
            request.EquipmentId <= 0 ||
            request.DriverId <= 0 ||
            !DateTime.TryParseExact(
                request.Date,
                "dd.MM.yyyy",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date))
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Укажите строки документа, корректную дату, технику и водителя."));
        }

        try
        {
            var success = await _expenseDocumentService.UpdateDocumentHeaderAsync(
                request.ExpenseIds,
                request.DocumentNumber,
                date,
                request.EquipmentId,
                request.DriverId,
                request.DestinationWarehouseId,
                context.CancellationToken);

            return new UpdateExpenseDocumentHeaderResponse { Success = success };
        }
        catch (ArgumentException exception)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, exception.Message));
        }
        catch (InvalidOperationException exception)
        {
            throw new RpcException(new Status(StatusCode.FailedPrecondition, exception.Message));
        }
    }

    private static void EnsureAuthenticated(ServerCallContext context)
    {
        if (context.GetHttpContext().User.Identity is { IsAuthenticated: false })
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "User is not authenticated"));
        }
    }

    private static bool TryParseIsoDate(string value, out DateTime date) =>
        DateTime.TryParseExact(
            value,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);

    private static Expense ToGrpcWarehouseTransfer(RequestManagement.Common.Models.Expense source)
    {
        var result = new Expense
        {
            Id = source.Id,
            Code = source.Code ?? string.Empty,
            ClientIssueId = source.ClientIssueId?.ToString() ?? string.Empty,
            Term = source.Term ?? 0,
            Stock = new ExpenseStock
            {
                Id = source.StockId,
                Warehouse = new ExpenseWarehouse
                {
                    Id = source.Stock.Warehouse.Id,
                    Name = source.Stock.Warehouse.Name,
                    Code = source.Stock.Warehouse.Code ?? string.Empty
                },
                Nomenclature = new ExpenseNomenclature
                {
                    Id = source.Stock.Nomenclature.Id,
                    Name = source.Stock.Nomenclature.Name,
                    Code = source.Stock.Nomenclature.Code,
                    UnitOfMeasure = source.Stock.Nomenclature.UnitOfMeasure,
                    Article = source.Stock.Nomenclature.Article ?? string.Empty
                },
                InitialQuantity = (double)source.Stock.InitialQuantity,
                ReceivedQuantity = (double)source.Stock.ReceivedQuantity,
                ConsumedQuantity = (double)source.Stock.ConsumedQuantity
            },
            Quantity = (double)source.Quantity,
            Equipment = new ExpenseEquipment
            {
                Id = source.Equipment.Id,
                Name = source.Equipment.Name,
                Code = source.Equipment.Code,
                LicensePlate = source.Equipment.StateNumber ?? string.Empty
            },
            Driver = new ExpenseDriver
            {
                Id = source.Driver.Id,
                Code = source.Driver.Code,
                FullName = source.Driver.FullName,
                ShortName = source.Driver.ShortName,
                Position = source.Driver.Position
            },
            Defect = new ExpenseDefect
            {
                Id = source.Defect.Id,
                Name = source.Defect.Name,
                DefectGroup = new ExpenseDefectGroup
                {
                    Id = source.Defect.DefectGroupId,
                    Name = source.Defect.DefectGroup.Name
                }
            },
            Date = source.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        if (source.DestinationWarehouse is { } destinationWarehouse)
        {
            result.DestinationWarehouse = new ExpenseWarehouse
            {
                Id = destinationWarehouse.Id,
                Name = destinationWarehouse.Name,
                Code = destinationWarehouse.Code ?? string.Empty
            };
        }

        return result;
    }

    public override async Task<CreateExpenseResponse> CreateExpense(CreateExpenseRequest request, ServerCallContext context)
    {
        var user = context.GetHttpContext().User;
        if (user.Identity is { IsAuthenticated: false })
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "User is not authenticated"));
        }
        var userId = 0;
        var value = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (value != null)
        {
            userId = int.Parse(value);
        }
        _logger.LogInformation("Creating new expense");
        var expense = new RequestManagement.Common.Models.Expense
        {
            StockId = request.StockId,
            Quantity = (decimal)request.Quantity,
            EquipmentId = request.EquipmentId,
            DriverId = request.DriverId,
            DefectId = request.DefectId,
            Term = request.Term,
            Date = DateTimeHelper.TryParseDto(request.Date, out var parsedDate) ? parsedDate : throw new FormatException(),
        };
        var newExpense = await _expenseService.CreateExpenseAsync(expense);
        await _expenseService.SaveUserLastSelectionAsync(userId, request.DriverId, request.EquipmentId);
        await _expenseService.SaveNomenclatureDefectMappingAsync(userId, newExpense.StockId, request.DefectId, request.Term);
        return new CreateExpenseResponse { Id = newExpense.Id };
    }

    public override async Task<UpdateExpenseResponse> UpdateExpense(UpdateExpenseRequest request, ServerCallContext context)
    {
        var user = context.GetHttpContext().User;
        if (user.Identity is { IsAuthenticated: false })
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "User is not authenticated"));
        }
        _logger.LogInformation("Updating expense with ID: {Id}", request.Id);
        var userId = 0;
        var value = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (value != null)
        {
            userId = int.Parse(value);
        }
        var expense = new Common.Models.Expense
        {
            Id = request.Id,
            StockId = request.StockId,
            Quantity = (decimal)request.Quantity,
            EquipmentId = request.EquipmentId,
            DriverId = request.DriverId,
            DefectId = request.DefectId,
            Date = DateTimeHelper.TryParseDto(request.Date, out var parsedDate) ? parsedDate : throw new FormatException(),
            Term = request.Term
        };

        bool success;
        try
        {
            var transferUpdate = await _warehouseTransferService.TryUpdateTransferExpenseAsync(
                expense,
                request.DestinationWarehouseId,
                context.CancellationToken);

            success = transferUpdate ?? await _expenseService.UpdateExpenseAsync(expense);
        }
        catch (InvalidOperationException exception)
        {
            throw new RpcException(new Status(StatusCode.FailedPrecondition, exception.Message));
        }

        await _expenseService.SaveUserLastSelectionAsync(userId, request.DriverId, request.EquipmentId);
        await _expenseService.SaveNomenclatureDefectMappingAsync(userId, expense.StockId, request.DefectId, request.Term);
        return new UpdateExpenseResponse { Success = success };
    }

    public override async Task<DeleteExpenseResponse> DeleteExpense(DeleteExpenseRequest request, ServerCallContext context)
    {
        _logger.LogInformation("Deleting expense with ID: {Id}", request.Id);

        var success = await _expenseService.DeleteExpenseAsync(request.Id);
        return new DeleteExpenseResponse { Success = success };
    }
    public override async Task<DeleteExpenseResponse> DeleteExpenses(DeleteExpensesRequest request, ServerCallContext context)
    {
        _logger.LogInformation("Deleting expense with IDs : {Id}", request.Id.ToList());

        var success = await _expenseService.DeleteExpensesAsync(request.Id.ToList());
        return new DeleteExpenseResponse { Success = success };
    }

    public override async Task<UploadMaterialExpenseResponse> UploadMaterialExpense(
        UploadMaterialExpenseRequest request, ServerCallContext context)
    {
        _logger.LogInformation("Uploading expense with excel file");
        var materialExpense =
            request.MaterialExpenses.Select(x => new RequestManagement.Common.Models.MaterialExpense
            {
                Number = x.Number,
                Date = DateTimeHelper.TryParseDto(x.Date, out var parsedDate) ? parsedDate : throw new FormatException(),
                DriverFullName = x.DriverFullName,
                EquipmentCode = x.EquipmentCode,
                NomenclatureArticle = x.NomenclatureArticle,
                NomenlatureUnitOfMeasure = x.NomenlatureUnitOfMeasure,
                DriverCode = x.DriverCode,
                NomenclatureName = x.NomenclatureName,
                EquipmentName = x.EquipmentName,
                NomenclatureCode = x.NomenclatureCode,
                Quantity = (decimal)x.Quantity,
            }).ToList();
        var success = await _expenseService.UploadMaterialsExpenseAsync(materialExpense, request.WarehouseId);
        return new UploadMaterialExpenseResponse
        {
            Success = success.Item1, MaterialExpenses =
            {
                success.Item2.Select(s => new MaterialExpense
                {
                    Number = s.Number,
                    Date = s.Date.ToString("dd.MM.yyyy"),
                    DriverFullName = s.DriverFullName,
                    EquipmentCode = s.EquipmentCode,
                    NomenclatureArticle = s.NomenclatureArticle,
                    NomenlatureUnitOfMeasure = s.NomenlatureUnitOfMeasure,
                    DriverCode = s.DriverCode,
                    NomenclatureName = s.NomenclatureName,
                    EquipmentName = s.EquipmentName,
                    NomenclatureCode = s.NomenclatureCode,
                    Quantity = (double)s.Quantity
                })
            }
        };
    }
}
