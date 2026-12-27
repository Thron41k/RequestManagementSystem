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

    public async Task<int> CreateCommissionsAsync(
        CommonCommissions commission,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commission);

        var response = await client.CreateCommissionsAsync(new CreateCommissionsRequest
        {
            Name = commission.Name,
            BranchName = commission.BranchName,
            ApproveActId = commission.ApproveForAct?.Id ?? 0,
            ApproveDefectAndLimitId = commission.ApproveForDefectAndLimit?.Id ?? 0,
            ChairmanId = commission.Chairman?.Id ?? 0,
            Member1Id = commission.Member1?.Id ?? 0,
            Member2Id = commission.Member2?.Id ?? 0,
            Member3Id = commission.Member3?.Id ?? 0,
            Member4Id = commission.Member4?.Id ?? 0
        }, cancellationToken: cancellationToken);

        return response.Id;
    }

    public async Task<bool> UpdateCommissionsAsync(
        CommonCommissions commission,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commission);

        var response = await client.UpdateCommissionsAsync(new UpdateCommissionsRequest
        {
            Id = commission.Id,
            Name = commission.Name,
            BranchName = commission.BranchName,
            ApproveActId = commission.ApproveForAct?.Id ?? 0,
            ApproveDefectAndLimitId = commission.ApproveForDefectAndLimit?.Id ?? 0,
            ChairmanId = commission.Chairman?.Id ?? 0,
            Member1Id = commission.Member1?.Id ?? 0,
            Member2Id = commission.Member2?.Id ?? 0,
            Member3Id = commission.Member3?.Id ?? 0,
            Member4Id = commission.Member4?.Id ?? 0
        }, cancellationToken: cancellationToken);

        return response.Success;
    }

    public async Task<bool> DeleteCommissionsAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var response = await client.DeleteCommissionsAsync(
            new DeleteCommissionsRequest { Id = id },
            cancellationToken: cancellationToken);

        return response.Success;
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