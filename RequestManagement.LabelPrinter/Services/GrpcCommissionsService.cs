using RequestManagement.Server.Controllers;
using CommonCommissions = RequestManagement.Common.Models.Commissions;
using CommonDriver = RequestManagement.Common.Models.Driver;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcCommissionsService(CommissionsService.CommissionsServiceClient client)
{
    public async Task<IReadOnlyList<CommonCommissions>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllCommissionsAsync(
            new GetAllCommissionsRequest(),
            cancellationToken: cancellationToken);

        return response.Commissions.Select(item => new CommonCommissions
        {
            Id = item.Id,
            Name = item.Name,
            BranchName = item.BranchName,
            ApproveForAct = Map(item.ApproveAct),
            ApproveForDefectAndLimit = Map(item.ApproveDefectAndLimit),
            Chairman = Map(item.Chairman),
            Member1 = Map(item.Member1),
            Member2 = Map(item.Member2),
            Member3 = Map(item.Member3),
            Member4 = Map(item.Member4)
        }).ToList();
    }

    private static CommonDriver? Map(CommissionsDriver? driver) =>
        driver is null ? null : new CommonDriver
        {
            Id = driver.Id,
            FullName = driver.FullName,
            ShortName = driver.ShortName,
            Position = driver.Position
        };
}