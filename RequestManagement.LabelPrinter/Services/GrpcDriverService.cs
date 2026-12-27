using RequestManagement.Server.Controllers;
using CommonDriver = RequestManagement.Common.Models.Driver;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcDriverService(DriverService.DriverServiceClient client)
{
    public async Task<IReadOnlyList<CommonDriver>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllDriversAsync(
            new GetAllDriversRequest(),
            cancellationToken: cancellationToken);

        return response.Drivers.Select(driver => new CommonDriver
        {
            Id = driver.Id,
            FullName = driver.FullName,
            ShortName = driver.ShortName,
            Position = driver.Position,
            Code = driver.Code
        }).ToList();
    }
}