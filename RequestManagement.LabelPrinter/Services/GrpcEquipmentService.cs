using RequestManagement.Common.Models;
using RequestManagement.Server.Controllers;
using CommonEquipment = RequestManagement.Common.Models.Equipment;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcEquipmentService(EquipmentService.EquipmentServiceClient client)
{
    public async Task<IReadOnlyList<CommonEquipment>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllEquipmentAsync(
            new GetAllEquipmentRequest(),
            cancellationToken: cancellationToken);

        return response.Equipment.Select(item => new CommonEquipment
        {
            Id = item.Id,
            Name = item.Name,
            ShortName = item.ShortName,
            StateNumber = item.LicensePlate,
            Code = item.Code,
            EquipmentGroup = item.EquipmentGroup is null
                ? null
                : new EquipmentGroup
                {
                    Id = item.EquipmentGroup.Id,
                    Name = item.EquipmentGroup.Name
                }
        }).ToList();
    }
}
