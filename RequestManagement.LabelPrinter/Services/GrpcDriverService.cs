using RequestManagement.Server.Controllers;
using CommonDriver = RequestManagement.Common.Models.Driver;
using ServerDriver = RequestManagement.Server.Controllers.Driver;

namespace RequestManagement.LabelPrinter.Services;

public sealed class GrpcDriverService(DriverService.DriverServiceClient client)
{
    public async Task<IReadOnlyList<CommonDriver>> GetAllAsync(
        string filter = "",
        CancellationToken cancellationToken = default)
    {
        var response = await client.GetAllDriversAsync(
            new GetAllDriversRequest { Filter = filter },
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

    public async Task<int> CreateAsync(
        CommonDriver driver,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(driver);

        var response = await client.CreateDriverAsync(
            new CreateDriverRequest { Driver = Map(driver) },
            cancellationToken: cancellationToken);

        return response.Id;
    }

    public async Task<bool> UpdateAsync(
        CommonDriver driver,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(driver);

        var response = await client.UpdateDriverAsync(
            new UpdateDriverRequest { Driver = Map(driver) },
            cancellationToken: cancellationToken);

        return response.Success;
    }

    public async Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var response = await client.DeleteDriverAsync(
            new DeleteDriverRequest { Id = id },
            cancellationToken: cancellationToken);

        return response.Success;
    }

    private static ServerDriver Map(CommonDriver driver) => new()
    {
        Id = driver.Id,
        FullName = driver.FullName,
        ShortName = driver.ShortName,
        Position = driver.Position,
        Code = driver.Code
    };
}