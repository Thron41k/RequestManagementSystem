using RequestManagement.Server.Controllers;
using CommonDefect = RequestManagement.Common.Models.Defect;
using ServerDefect = RequestManagement.Server.Controllers.Defect;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcDefectService(DefectService.DefectServiceClient client)
{
    public async Task<IReadOnlyList<CommonDefect>> GetAllAsync(
        string filter = "",
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllDefectsAsync(
            new GetAllDefectsRequest { Filter = filter },
            cancellationToken: cancellationToken);

        return response.Defect.Select(defect => new CommonDefect
        {
            Id = defect.Id,
            Name = defect.Name,
            DefectGroupId = defect.DefectGroupId
        }).ToList();
    }

    public async Task<int> CreateAsync(
        CommonDefect defect,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(defect);

        var response = await client.CreateDefectAsync(
            new CreateDefectRequest { Defect = Map(defect) },
            cancellationToken: cancellationToken);

        return response.Id;
    }

    public async Task<bool> UpdateAsync(
        CommonDefect defect,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(defect);

        var response = await client.UpdateDefectAsync(
            new UpdateDefectRequest { Defect = Map(defect) },
            cancellationToken: cancellationToken);

        return response.Success;
    }

    public async Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var response = await client.DeleteDefectAsync(
            new DeleteDefectRequest { Id = id },
            cancellationToken: cancellationToken);

        return response.Success;
    }

    private static ServerDefect Map(CommonDefect defect) => new()
    {
        Id = defect.Id,
        Name = defect.Name,
        DefectGroupId = defect.DefectGroupId
    };
}