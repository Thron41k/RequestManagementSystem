using RequestManagement.Server.Controllers;
using CommonDefect = RequestManagement.Common.Models.Defect;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcDefectService(DefectService.DefectServiceClient client)
{
    public async Task<IReadOnlyList<CommonDefect>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllDefectsAsync(
            new GetAllDefectsRequest(),
            cancellationToken: cancellationToken);

        return response.Defect.Select(defect => new CommonDefect
        {
            Id = defect.Id,
            Name = defect.Name,
            DefectGroupId = defect.DefectGroupId
        }).ToList();
    }
}