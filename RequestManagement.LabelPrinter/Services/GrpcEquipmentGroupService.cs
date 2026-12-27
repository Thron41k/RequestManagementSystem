using RequestManagement.Server.Controllers;
using CommonEquipmentGroup = RequestManagement.Common.Models.EquipmentGroup;
using CommonEquipment = RequestManagement.Common.Models.Equipment;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcEquipmentGroupService(EquipmentGroupService.EquipmentGroupServiceClient client)
{
    public async Task<IReadOnlyList<CommonEquipmentGroup>> GetAllAsync(
        string filter = "",
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllEquipmentGroupsAsync(
            new GetAllEquipmentGroupsRequest { Filter = filter },
            cancellationToken: cancellationToken);

        return response.EquipmentGroups.Select(group => new CommonEquipmentGroup
        {
            Id = group.Id,
            Name = group.Name,
            Equipments = group.Equipments.Select(item => new CommonEquipment
            {
                Id = item.Id,
                Name = item.Name,
                ShortName = item.ShortName,
                StateNumber = item.LicensePlate,
                Code = item.Code
            }).ToList()
        }).ToList();
    }

    public async Task<int> CreateAsync(
        CommonEquipmentGroup group,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(group);

        var response = await client.CreateEquipmentGroupAsync(
            new CreateEquipmentGroupRequest
            {
                EquipmentGroup = new RequestManagement.Server.Controllers.EquipmentGroup
                {
                    Name = group.Name
                }
            },
            cancellationToken: cancellationToken);

        return response.Id;
    }

    public async Task<bool> UpdateAsync(
        CommonEquipmentGroup group,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(group);

        var response = await client.UpdateEquipmentGroupAsync(
            new UpdateEquipmentGroupRequest
            {
                EquipmentGroup = new RequestManagement.Server.Controllers.EquipmentGroup
                {
                    Id = group.Id,
                    Name = group.Name
                }
            },
            cancellationToken: cancellationToken);

        return response.Success;
    }

    public async Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var response = await client.DeleteEquipmentGroupAsync(
            new DeleteEquipmentGroupRequest { Id = id },
            cancellationToken: cancellationToken);

        return response.Success;
    }
}