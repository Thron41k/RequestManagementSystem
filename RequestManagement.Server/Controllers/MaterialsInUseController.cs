using Grpc.Core;
using System.Globalization;
using Microsoft.Extensions.Logging;
using RequestManagement.Common.Interfaces;
using RequestManagement.Common.Utilities;
using RequestManagement.Server.Converters;

namespace RequestManagement.Server.Controllers;

public class MaterialsInUseController(IMaterialsInUseService materialsInUseService, ILogger<MaterialsInUseController> logger)
    : MaterialsInUseService.MaterialsInUseServiceBase
{
    private readonly IMaterialsInUseService _materialsInUseService = materialsInUseService ?? throw new ArgumentNullException(nameof(materialsInUseService));
    private readonly ILogger<MaterialsInUseController> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public override async Task<GetAllMaterialsInUseResponse> GetAllMaterialsInUse(GetAllMaterialsInUseRequest request, ServerCallContext context)
    {
        var user = context.GetHttpContext().User;
        if (user.Identity is { IsAuthenticated: false })
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "User is not authenticated"));
        }
        _logger.LogInformation("Getting all materialsInUses by filter");
        var materialsInUseList = await _materialsInUseService.GetAllMaterialsInUseAsync(request.FinanciallyResponsiblePersonId, request.Filter);
        return MaterialsInUseConverter.ToGrpc(materialsInUseList);
    }

    public override async Task<GetAllMaterialsInUseResponse> GetAllMaterialsInUseForOff(GetAllMaterialsInUseForOffRequest request, ServerCallContext context)
    {
        var user = context.GetHttpContext().User;
        if (user.Identity is { IsAuthenticated: false })
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "User is not authenticated"));
        }
        _logger.LogInformation("Getting materials in use for MOL {MolId} for date range {DateFrom} — {DateTo}",
            request.FinanciallyResponsiblePersonId,
            request.DateFrom,
            request.DateTo);

        List<RequestManagement.Common.Models.MaterialsInUse> materialsInUseList;
        if (!string.IsNullOrWhiteSpace(request.DateFrom) ||
            !string.IsNullOrWhiteSpace(request.DateTo))
        {
            if (!TryParseIsoDate(request.DateFrom, out var dateFrom) ||
                !TryParseIsoDate(request.DateTo, out var dateTo) ||
                dateFrom > dateTo)
            {
                throw new RpcException(new Status(
                    StatusCode.InvalidArgument,
                    "Укажите корректный период в формате yyyy-MM-dd."));
            }

            materialsInUseList = await _materialsInUseService.GetAllMaterialsInUseForOffAsync(
                request.FinanciallyResponsiblePersonId,
                dateFrom,
                dateTo);
        }
        else
        {
            materialsInUseList = await _materialsInUseService.GetAllMaterialsInUseForOffAsync(
                request.FinanciallyResponsiblePersonId,
                DateTime.Parse(request.DateForOff, CultureInfo.InvariantCulture));
        }

        return MaterialsInUseConverter.ToGrpc(materialsInUseList);
    }

    private static bool TryParseIsoDate(string value, out DateTime date) =>
        DateTime.TryParseExact(
            value,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);

    public override async Task<UploadMaterialsInUseResponse> UploadMaterialsInUse(UploadMaterialsInUseRequest request, ServerCallContext context)
    {
        var user = context.GetHttpContext().User;
        if (user.Identity is { IsAuthenticated: false })
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "User is not authenticated"));
        }
        _logger.LogInformation("Upload materialsInUses from Client");
        var result = await _materialsInUseService.UploadMaterialsInUseAsync(request.MaterialsInUse.Select(x=> new Common.Models.MaterialsInUseForUpload
        {
            DocumentNumber = x.DocumentNumber,
            Date = x.Date,
            Quantity = (decimal)x.Quantity,
            NomenclatureCode = x.NomenclatureCode,
            NomenclatureName = x.NomenclatureName,
            NomenclatureArticle = x.NomenclatureArticle,
            NomenclatureUnitOfMeasure = x.NomenclatureUnitOfMeasure,
            EquipmentName = x.EquipmentName,
            EquipmentCode = x.EquipmentCode,
            FinanciallyResponsiblePersonFullName = x.FinanciallyResponsiblePersonFullName,
            FinanciallyResponsiblePersonCode = x.FinanciallyResponsiblePersonFullCode
        }).ToList());
        return new UploadMaterialsInUseResponse{Success = result };
    }

    public override async Task<CreateMaterialsInUseResponse> CreateMaterialsInUse(CreateMaterialsInUseRequest request, ServerCallContext context)
    {
        _logger.LogInformation("Creating new MaterialsInUse with DocumentNumber: {Name}", request.MaterialsInUse.DocumentNumber);

        var materialsInUse = new Common.Models.MaterialsInUse
        {
            DocumentNumber = request.MaterialsInUse.DocumentNumber,
            Date = DateTimeHelper.TryParseDto(request.MaterialsInUse.Date, out var parsedDate) ? parsedDate : throw new FormatException(),
            Quantity = (decimal)request.MaterialsInUse.Quantity,
            NomenclatureId = request.MaterialsInUse.NomenclatureId,
            EquipmentId = request.MaterialsInUse.EquipmentId,
            FinanciallyResponsiblePersonId = request.MaterialsInUse.FinanciallyResponsiblePersonId,
            IsOut = request.MaterialsInUse.IsOut,
            ReasonForWriteOff = new Common.Models.ReasonsForWritingOffMaterialsFromOperation
            {
                Id = request.MaterialsInUse.MaterialsInUseDriverReasonsForWritingOffMaterialsFromOperation.Id,
                Reason = request.MaterialsInUse.MaterialsInUseDriverReasonsForWritingOffMaterialsFromOperation.Reason
            },
            DocumentNumberForWriteOff = request.MaterialsInUse.DocumentNumberForWriteOff,
            DateForWriteOff = DateTimeHelper.TryParseDto(request.MaterialsInUse.DateForWriteOff, out var parsedDateForWriteOff) ? parsedDateForWriteOff : throw new FormatException()
        };

        var id = await _materialsInUseService.CreateMaterialsInUseAsync(materialsInUse);
        return new CreateMaterialsInUseResponse { Id = id };
    }

    public override async Task<CreateMaterialsInUseAnyResponse> CreateMaterialsInUseAny(
        CreateMaterialsInUseAnyRequest request,
        ServerCallContext context)
    {
        _logger.LogInformation("Creating {Count} MaterialsInUse records", request.MaterialsInUse.Count);
        _logger.LogError("Вот так хуйня - {0}", request.MaterialsInUse[0].ExpenseId);
        var materialsInUseList = request.MaterialsInUse.Select(dto => new Common.Models.MaterialsInUse
        {
            DocumentNumber = dto.DocumentNumber,
            Date = DateTimeHelper.TryParseDto(dto.Date, out var parsedDate)
                ? parsedDate
                : throw new FormatException($"Invalid date format in DocumentNumber: {dto.DocumentNumber}"),
            Quantity = (decimal)dto.Quantity,
            NomenclatureId = dto.NomenclatureId,
            EquipmentId = dto.EquipmentId,
            FinanciallyResponsiblePersonId = dto.FinanciallyResponsiblePersonId,
            IsOut = dto.IsOut,
            Term = dto.Term,
            ExpenseId = dto.ExpenseId
        }).ToList();

        var ids = await _materialsInUseService.CreateMaterialsInUseAnyAsync(materialsInUseList);

        return new CreateMaterialsInUseAnyResponse
        {
           Success = true
        };
    }


    public override async Task<UpdateMaterialsInUseResponse> UpdateMaterialsInUse(UpdateMaterialsInUseRequest request, ServerCallContext context)
    {
        _logger.LogInformation("Updating materialsInUse with ID: {Id}", request.MaterialsInUse.Id);
        var materialsInUse = new Common.Models.MaterialsInUse
        {
            Id = request.MaterialsInUse.Id,
            DocumentNumber = request.MaterialsInUse.DocumentNumber,
            Date = DateTimeHelper.TryParseDto(request.MaterialsInUse.Date, out var parsedDate) ? parsedDate : throw new FormatException(),
            Quantity = (decimal)request.MaterialsInUse.Quantity,
            NomenclatureId = request.MaterialsInUse.NomenclatureId,
            EquipmentId = request.MaterialsInUse.EquipmentId,
            FinanciallyResponsiblePersonId = request.MaterialsInUse.FinanciallyResponsiblePersonId,
            IsOut = request.MaterialsInUse.IsOut,
            ReasonForWriteOffId = request.MaterialsInUse.MaterialsInUseDriverReasonsForWritingOffMaterialsFromOperation.Id,
            ReasonForWriteOff = new Common.Models.ReasonsForWritingOffMaterialsFromOperation
            {
                Id = request.MaterialsInUse.MaterialsInUseDriverReasonsForWritingOffMaterialsFromOperation.Id,
                Reason = request.MaterialsInUse.MaterialsInUseDriverReasonsForWritingOffMaterialsFromOperation.Reason
            },
            DocumentNumberForWriteOff = request.MaterialsInUse.DocumentNumberForWriteOff,
            DateForWriteOff = DateTimeHelper.TryParseDto(request.MaterialsInUse.DateForWriteOff, out var parsedDateForWriteOff) ? parsedDateForWriteOff : throw new FormatException()
        };
        var success = await _materialsInUseService.UpdateMaterialsInUseAsync(materialsInUse);
        return new UpdateMaterialsInUseResponse { Success = success };
    }

    public override async Task<UpdateMaterialsInUseResponse> UpdateMaterialsInUseAny(UpdateMaterialsInUseAnyRequest request, ServerCallContext context)
    {
        _logger.LogInformation("Updating materialsInUseAny with IDs");
        var materialsInUseAny = request.MaterialsInUse.Select(x=> new Common.Models.MaterialsInUse
        {
            Id = x.Id,
            DocumentNumber = x.DocumentNumber,
            Date = DateTimeHelper.TryParseDto(x.Date, out var parsedDate) ? parsedDate : throw new FormatException(),
            Quantity = (decimal)x.Quantity,
            NomenclatureId = x.NomenclatureId,
            EquipmentId = x.EquipmentId,
            FinanciallyResponsiblePersonId = x.FinanciallyResponsiblePersonId,
            IsOut = x.IsOut,
            ReasonForWriteOffId = x.MaterialsInUseDriverReasonsForWritingOffMaterialsFromOperation.Id,
            ReasonForWriteOff = new Common.Models.ReasonsForWritingOffMaterialsFromOperation
            {
                Id = x.MaterialsInUseDriverReasonsForWritingOffMaterialsFromOperation.Id,
                Reason = x.MaterialsInUseDriverReasonsForWritingOffMaterialsFromOperation.Reason
            },
            DocumentNumberForWriteOff = x.DocumentNumberForWriteOff,
            DateForWriteOff = DateTimeHelper.TryParseDto(x.DateForWriteOff, out var parsedDateForWriteOff) ? parsedDateForWriteOff : throw new FormatException()
        }) ;
        var success = await _materialsInUseService.UpdateMaterialsInUseAnyAsync(materialsInUseAny.ToList());
        return new UpdateMaterialsInUseResponse { Success = success };
    }

    public override async Task<DeleteMaterialsInUseResponse> DeleteMaterialsInUse(DeleteMaterialsInUseRequest request, ServerCallContext context)
    {
        _logger.LogInformation("Deleting materialsInUse with ID: {Id}", request.Id);
        var success = await _materialsInUseService.DeleteMaterialsInUseAsync(request.Id);
        return new DeleteMaterialsInUseResponse { Success = success };
    }
}