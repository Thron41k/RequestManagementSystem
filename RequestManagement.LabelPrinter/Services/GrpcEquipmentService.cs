using RequestManagement.Common.Models;
using RequestManagement.Server.Controllers;
using CommonEquipment = RequestManagement.Common.Models.Equipment;
using ServerEquipmentGroup = RequestManagement.Server.Controllers.EquipmentEquipmentGroup;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcEquipmentService(EquipmentService.EquipmentServiceClient client)
{
    public async Task<IReadOnlyList<CommonEquipment>> GetAllAsync(
        string filter = "",
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllEquipmentAsync(
            new GetAllEquipmentRequest { Filter = filter },
            cancellationToken: cancellationToken);

        return response.Equipment.Select(item => new CommonEquipment
        {
            Id = item.Id,
            Name = item.Name,
            ShortName = item.ShortName,
            StateNumber = item.LicensePlate,
            Code = item.Code,
            EquipmentGroupId = item.EquipmentGroup?.Id,
            EquipmentGroup = item.EquipmentGroup is null
                ? null
                : new EquipmentGroup
                {
                    Id = item.EquipmentGroup.Id,
                    Name = item.EquipmentGroup.Name
                }
        }).ToList();
    }

    public async Task<int> CreateAsync(
        CommonEquipment equipment,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(equipment);

        var response = await client.CreateEquipmentAsync(new CreateEquipmentRequest
        {
            Name = equipment.Name,
            LicensePlate = equipment.StateNumber ?? string.Empty,
            Code = equipment.Code,
            ShortName = equipment.ShortName ?? string.Empty,
            EquipmentGroupId = equipment.EquipmentGroupId ?? equipment.EquipmentGroup?.Id ?? 1
        }, cancellationToken: cancellationToken);

        return response.Id;
    }

    public async Task<bool> UpdateAsync(
        CommonEquipment equipment,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(equipment);

        var response = await client.UpdateEquipmentAsync(new UpdateEquipmentRequest
        {
            Id = equipment.Id,
            Name = equipment.Name,
            LicensePlate = equipment.StateNumber ?? string.Empty,
            Code = equipment.Code,
            ShortName = equipment.ShortName ?? string.Empty,
            EquipmentGroupId = equipment.EquipmentGroupId ?? equipment.EquipmentGroup?.Id ?? 1
        }, cancellationToken: cancellationToken);

        return response.Success;
    }

    public async Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var response = await client.DeleteEquipmentAsync(
            new DeleteEquipmentRequest { Id = id },
            cancellationToken: cancellationToken);

        return response.Success;
    }
}