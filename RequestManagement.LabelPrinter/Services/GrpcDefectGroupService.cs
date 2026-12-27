using RequestManagement.Server.Controllers;
using CommonDefectGroup = RequestManagement.Common.Models.DefectGroup;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcDefectGroupService(DefectGroupService.DefectGroupServiceClient client)
{
    public async Task<IReadOnlyList<CommonDefectGroup>> GetAllAsync(
        string filter = "",
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllDefectGroupsAsync(
            new GetAllDefectGroupsRequest { Filter = filter },
            cancellationToken: cancellationToken);

        return response.DefectGroup.Select(group => new CommonDefectGroup
        {
            Id = group.Id,
            Name = group.Name
        }).ToList();
    }
}