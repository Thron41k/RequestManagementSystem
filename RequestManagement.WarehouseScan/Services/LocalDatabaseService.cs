using System.Globalization;
using Microsoft.Maui.Storage;
using RequestManagement.WarehouseScan.Models;
using SQLite;

namespace RequestManagement.WarehouseScan.Services;

public sealed class LocalDatabaseService
{
    private const string VersionKey = "snapshot-version";
    private const string LastSyncKey = "last-sync-utc";

    private readonly SQLiteAsyncConnection _database = new(
        Path.Combine(FileSystem.AppDataDirectory, "warehouse-scan.db3"));

    private readonly SemaphoreSlim _initializationLock = new(1, 1);
    private bool _initialized;

    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        await _initializationLock.WaitAsync();
        try
        {
            if (_initialized)
            {
                return;
            }

            await _database.CreateTableAsync<LocalNomenclature>();
            await _database.CreateTableAsync<LocalWarehouse>();
            await _database.CreateTableAsync<LocalStock>();
            await _database.CreateTableAsync<LocalIncomingQrLink>();
            await _database.CreateTableAsync<LocalSyncState>();

            _initialized = true;
        }
        finally
        {
            _initializationLock.Release();
        }
    }

    public async Task<string> GetVersionAsync()
    {
        await InitializeAsync();
        var state = await _database.Table<LocalSyncState>()
            .Where(item => item.Key == VersionKey)
            .FirstOrDefaultAsync();

        return state?.Value ?? string.Empty;
    }

    public async Task<bool> HasSnapshotAsync()
    {
        var version = await GetVersionAsync();
        return !string.IsNullOrWhiteSpace(version);
    }

    public async Task<DateTime?> GetLastSyncAtUtcAsync()
    {
        await InitializeAsync();
        var state = await _database.Table<LocalSyncState>()
            .Where(item => item.Key == LastSyncKey)
            .FirstOrDefaultAsync();

        return DateTime.TryParse(
            state?.Value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var value)
            ? value
            : null;
    }

    public async Task MarkSynchronizedAsync(DateTime synchronizedAtUtc)
    {
        await InitializeAsync();
        await _database.InsertOrReplaceAsync(new LocalSyncState
        {
            Key = LastSyncKey,
            Value = synchronizedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)
        });
    }

    public async Task ApplySnapshotAsync(
        string version,
        IReadOnlyCollection<LocalNomenclature> nomenclatures,
        IReadOnlyCollection<LocalWarehouse> warehouses,
        IReadOnlyCollection<LocalStock> stocks,
        IReadOnlyCollection<LocalIncomingQrLink> incomingQrLinks,
        DateTime synchronizedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentNullException.ThrowIfNull(nomenclatures);
        ArgumentNullException.ThrowIfNull(warehouses);
        ArgumentNullException.ThrowIfNull(stocks);
        ArgumentNullException.ThrowIfNull(incomingQrLinks);

        await InitializeAsync();

        var syncTime = synchronizedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

        // Replace all synchronized tables in one SQLite transaction. If the
        // process is interrupted, the previous complete snapshot stays intact.
        await _database.RunInTransactionAsync(connection =>
        {
            connection.DeleteAll<LocalIncomingQrLink>();
            connection.DeleteAll<LocalStock>();
            connection.DeleteAll<LocalNomenclature>();
            connection.DeleteAll<LocalWarehouse>();

            foreach (var item in nomenclatures)
            {
                connection.Insert(item);
            }

            foreach (var item in warehouses)
            {
                connection.Insert(item);
            }

            foreach (var item in stocks)
            {
                connection.Insert(item);
            }

            foreach (var item in incomingQrLinks)
            {
                connection.Insert(item);
            }

            connection.InsertOrReplace(new LocalSyncState
            {
                Key = VersionKey,
                Value = version
            });

            connection.InsertOrReplace(new LocalSyncState
            {
                Key = LastSyncKey,
                Value = syncTime
            });
        });
    }

    public async Task<List<LocalWarehouse>> GetWarehousesAsync()
    {
        await InitializeAsync();
        return await _database.Table<LocalWarehouse>()
            .OrderBy(item => item.Name)
            .ToListAsync();
    }

    public async Task<LocalIncomingQrLink?> FindIncomingQrLinkAsync(int incomingId)
    {
        await InitializeAsync();
        return await _database.Table<LocalIncomingQrLink>()
            .Where(item => item.IncomingId == incomingId)
            .FirstOrDefaultAsync();
    }

    public async Task<LocalNomenclature?> FindNomenclatureAsync(int nomenclatureId)
    {
        await InitializeAsync();
        return await _database.Table<LocalNomenclature>()
            .Where(item => item.Id == nomenclatureId)
            .FirstOrDefaultAsync();
    }

    public async Task<double?> GetStockBalanceAsync(int warehouseId, int nomenclatureId)
    {
        await InitializeAsync();

        var stocks = await _database.Table<LocalStock>()
            .Where(item =>
                item.WarehouseId == warehouseId &&
                item.NomenclatureId == nomenclatureId)
            .ToListAsync();

        return stocks.Count == 0
            ? null
            : stocks.Sum(item => item.FinalQuantity);
    }
}
