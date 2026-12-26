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
            await _database.CreateTableAsync<LocalEquipment>();
            await _database.CreateTableAsync<LocalDriver>();
            await _database.CreateTableAsync<LocalIssue>();
            await _database.CreateTableAsync<LocalSyncState>();

            // Backfill stable upload keys for issues created by older app versions.
            var legacyIssues = await _database.Table<LocalIssue>().ToListAsync();
            foreach (var issue in legacyIssues)
            {
                var changed = false;
                if (string.IsNullOrWhiteSpace(issue.ClientIssueId))
                {
                    issue.ClientIssueId = Guid.NewGuid().ToString("D");
                    changed = true;
                }

                if (issue.LastUploadError is null)
                {
                    issue.LastUploadError = string.Empty;
                    changed = true;
                }

                if (changed)
                {
                    await _database.UpdateAsync(issue);
                }
            }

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
        IReadOnlyCollection<LocalEquipment> equipment,
        IReadOnlyCollection<LocalDriver> drivers,
        DateTime synchronizedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentNullException.ThrowIfNull(nomenclatures);
        ArgumentNullException.ThrowIfNull(warehouses);
        ArgumentNullException.ThrowIfNull(stocks);
        ArgumentNullException.ThrowIfNull(incomingQrLinks);
        ArgumentNullException.ThrowIfNull(equipment);
        ArgumentNullException.ThrowIfNull(drivers);

        await InitializeAsync();

        var syncTime = synchronizedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

        // Replace all synchronized tables in one SQLite transaction. If the
        // process is interrupted, the previous complete snapshot stays intact.
        await _database.RunInTransactionAsync(connection =>
        {
            connection.DeleteAll<LocalIncomingQrLink>();
            connection.DeleteAll<LocalEquipment>();
            connection.DeleteAll<LocalDriver>();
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

            foreach (var item in equipment)
            {
                connection.Insert(item);
            }

            foreach (var item in drivers)
            {
                connection.Insert(item);
            }

            // PendingIssues is deliberately not part of the synchronized snapshot.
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

    public async Task<List<LocalNomenclature>> GetNomenclaturesAsync()
    {
        await InitializeAsync();
        return await _database.Table<LocalNomenclature>()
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

    /// <summary>
    /// Resolves a legacy numeric QR as either the old WPF nomenclature ID
    /// or the old LabelPrinter incoming ID. Both candidates are returned
    /// when the numeric identifiers collide.
    /// </summary>
    public async Task<List<LocalNomenclature>> FindLegacyQrCandidatesAsync(int legacyId)
    {
        if (legacyId <= 0)
        {
            return [];
        }

        await InitializeAsync();

        var candidates = new List<LocalNomenclature>(capacity: 2);

        var directNomenclature = await _database.Table<LocalNomenclature>()
            .Where(item => item.Id == legacyId)
            .FirstOrDefaultAsync();

        if (directNomenclature is not null)
        {
            candidates.Add(directNomenclature);
        }

        var incomingLink = await _database.Table<LocalIncomingQrLink>()
            .Where(item => item.IncomingId == legacyId)
            .FirstOrDefaultAsync();

        if (incomingLink is not null &&
            candidates.All(item => item.Id != incomingLink.NomenclatureId))
        {
            var linkedNomenclature = await _database.Table<LocalNomenclature>()
                .Where(item => item.Id == incomingLink.NomenclatureId)
                .FirstOrDefaultAsync();

            if (linkedNomenclature is not null)
            {
                candidates.Add(linkedNomenclature);
            }
        }

        return candidates;
    }

    public async Task<LocalNomenclature?> FindNomenclatureAsync(int nomenclatureId)
    {
        await InitializeAsync();
        return await _database.Table<LocalNomenclature>()
            .Where(item => item.Id == nomenclatureId)
            .FirstOrDefaultAsync();
    }

    public async Task<Dictionary<int, double>> GetStockBalancesAsync(int warehouseId)
    {
        if (warehouseId <= 0)
        {
            return [];
        }

        await InitializeAsync();

        var stocks = await _database.Table<LocalStock>()
            .Where(item => item.WarehouseId == warehouseId)
            .ToListAsync();

        return stocks
            .GroupBy(item => item.NomenclatureId)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(item => item.FinalQuantity));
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

    public async Task<Dictionary<int, double>> GetAvailableStockBalancesAsync(int warehouseId)
    {
        if (warehouseId <= 0)
        {
            return [];
        }

        await InitializeAsync();

        var balances = await GetStockBalancesAsync(warehouseId);
        var pendingIssues = await _database.Table<LocalIssue>()
            .Where(item => item.SourceWarehouseId == warehouseId)
            .ToListAsync();

        foreach (var group in pendingIssues.GroupBy(item => item.NomenclatureId))
        {
            if (balances.TryGetValue(group.Key, out var balance))
            {
                balances[group.Key] = Math.Max(0, balance - group.Sum(item => item.Quantity));
            }
        }

        return balances;
    }

    public async Task<double> GetAvailableQuantityForIssueAsync(
        int sourceWarehouseId,
        int nomenclatureId,
        int? excludedIssueId = null)
    {
        if (sourceWarehouseId <= 0 || nomenclatureId <= 0)
        {
            return 0;
        }

        await InitializeAsync();

        var stocks = await _database.Table<LocalStock>()
            .Where(item =>
                item.WarehouseId == sourceWarehouseId &&
                item.NomenclatureId == nomenclatureId)
            .ToListAsync();

        var pendingIssues = await _database.Table<LocalIssue>()
            .Where(item =>
                item.SourceWarehouseId == sourceWarehouseId &&
                item.NomenclatureId == nomenclatureId)
            .ToListAsync();

        var reserved = pendingIssues
            .Where(item => item.Id != excludedIssueId)
            .Sum(item => item.Quantity);

        return Math.Max(0, stocks.Sum(item => item.FinalQuantity) - reserved);
    }

    public async Task<List<LocalEquipment>> GetEquipmentAsync()
    {
        await InitializeAsync();
        return await _database.Table<LocalEquipment>()
            .OrderBy(item => item.Name)
            .ToListAsync();
    }

    public async Task<List<LocalDriver>> GetDriversAsync()
    {
        await InitializeAsync();
        return await _database.Table<LocalDriver>()
            .OrderBy(item => item.FullName)
            .ToListAsync();
    }

    public async Task<int> GetPendingIssueCountAsync()
    {
        await InitializeAsync();
        return await _database.Table<LocalIssue>().CountAsync();
    }

    public async Task<List<LocalIssue>> GetPendingIssuesAsync()
    {
        await InitializeAsync();
        return await _database.Table<LocalIssue>()
            .OrderByDescending(item => item.CreatedAtUtc)
            .ToListAsync();
    }

    public async Task<LocalIssue?> GetPendingIssueAsync(int issueId)
    {
        await InitializeAsync();
        return await _database.Table<LocalIssue>()
            .Where(item => item.Id == issueId)
            .FirstOrDefaultAsync();
    }

    public async Task SavePendingIssueAsync(LocalIssue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);

        if (issue.NomenclatureId <= 0 ||
            issue.SourceWarehouseId <= 0 ||
            issue.DestinationWarehouseId <= 0)
        {
            throw new InvalidOperationException("Не выбрана номенклатура или склад.");
        }

        if (issue.SourceWarehouseId == issue.DestinationWarehouseId)
        {
            throw new InvalidOperationException("Склад назначения должен отличаться от склада списания.");
        }

        if (!double.IsFinite(issue.Quantity) || issue.Quantity <= 0)
        {
            throw new InvalidOperationException("Количество должно быть больше нуля.");
        }

        await InitializeAsync();

        await _database.RunInTransactionAsync(connection =>
        {
            var existing = issue.Id > 0 ? connection.Find<LocalIssue>(issue.Id) : null;
            if (issue.Id > 0 && existing is null)
            {
                throw new InvalidOperationException("Выдача уже удалена или недоступна для изменения.");
            }

            if (connection.Find<LocalWarehouse>(issue.SourceWarehouseId) is null)
            {
                throw new InvalidOperationException("Склад списания отсутствует в локальной базе.");
            }

            if (connection.Find<LocalWarehouse>(issue.DestinationWarehouseId) is null)
            {
                throw new InvalidOperationException("Склад назначения отсутствует в локальной базе.");
            }

            var stocks = connection.Table<LocalStock>()
                .Where(item =>
                    item.WarehouseId == issue.SourceWarehouseId &&
                    item.NomenclatureId == issue.NomenclatureId)
                .ToList();

            var reserved = connection.Table<LocalIssue>()
                .Where(item =>
                    item.SourceWarehouseId == issue.SourceWarehouseId &&
                    item.NomenclatureId == issue.NomenclatureId)
                .ToList()
                .Where(item => item.Id != issue.Id)
                .Sum(item => item.Quantity);

            var available = Math.Max(0, stocks.Sum(item => item.FinalQuantity) - reserved);
            if (issue.Quantity > available + 0.0000001)
            {
                throw new InvalidOperationException(
                    $"Недостаточно остатка. Доступно: {available:0.###}.");
            }

            var now = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            issue.ClientIssueId = string.IsNullOrWhiteSpace(existing?.ClientIssueId)
                ? (string.IsNullOrWhiteSpace(issue.ClientIssueId)
                    ? Guid.NewGuid().ToString("D")
                    : issue.ClientIssueId)
                : existing.ClientIssueId;
            issue.CreatedAtUtc = existing?.CreatedAtUtc ?? now;
            issue.UpdatedAtUtc = now;
            issue.LastUploadError = string.Empty;

            if (existing is null)
            {
                connection.Insert(issue);
            }
            else
            {
                connection.Update(issue);
            }
        });
    }

    public async Task SetPendingIssueUploadErrorAsync(int issueId, string error)
    {
        if (issueId <= 0)
        {
            return;
        }

        await InitializeAsync();
        var issue = await _database.FindAsync<LocalIssue>(issueId);
        if (issue is null)
        {
            return;
        }

        issue.LastUploadError = error ?? string.Empty;
        await _database.UpdateAsync(issue);
    }

    public Task UpdatePendingIssuesDestinationAsync(
        IEnumerable<int> issueIds,
        LocalWarehouse destinationWarehouse)
    {
        ArgumentNullException.ThrowIfNull(destinationWarehouse);
        if (destinationWarehouse.Id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(destinationWarehouse));
        }

        return UpdatePendingIssuesAsync(issueIds, (connection, issues, updatedAt) =>
        {
            var storedWarehouse = connection.Find<LocalWarehouse>(destinationWarehouse.Id)
                ?? throw new InvalidOperationException("Склад назначения отсутствует в локальной базе.");

            if (issues.Any(issue => issue.SourceWarehouseId == storedWarehouse.Id))
            {
                throw new InvalidOperationException(
                    "Выбранный склад назначения совпадает со складом списания хотя бы одной отмеченной выдачи.");
            }

            foreach (var issue in issues)
            {
                issue.DestinationWarehouseId = storedWarehouse.Id;
                issue.DestinationWarehouseName = storedWarehouse.Name;
                issue.UpdatedAtUtc = updatedAt;
                issue.LastUploadError = string.Empty;
                connection.Update(issue);
            }
        });
    }

    public Task UpdatePendingIssuesEquipmentAsync(
        IEnumerable<int> issueIds,
        LocalEquipment? equipment)
    {
        if (equipment is { Id: <= 0 })
        {
            throw new ArgumentOutOfRangeException(nameof(equipment));
        }

        return UpdatePendingIssuesAsync(issueIds, (connection, issues, updatedAt) =>
        {
            var storedEquipment = equipment is null
                ? null
                : connection.Find<LocalEquipment>(equipment.Id)
                    ?? throw new InvalidOperationException("Техника отсутствует в локальной базе.");

            foreach (var issue in issues)
            {
                issue.EquipmentId = storedEquipment?.Id;
                issue.EquipmentName = storedEquipment?.DisplayName ?? string.Empty;
                issue.UpdatedAtUtc = updatedAt;
                issue.LastUploadError = string.Empty;
                connection.Update(issue);
            }
        });
    }

    public Task UpdatePendingIssuesDriverAsync(
        IEnumerable<int> issueIds,
        LocalDriver? driver)
    {
        if (driver is { Id: <= 0 })
        {
            throw new ArgumentOutOfRangeException(nameof(driver));
        }

        return UpdatePendingIssuesAsync(issueIds, (connection, issues, updatedAt) =>
        {
            var storedDriver = driver is null
                ? null
                : connection.Find<LocalDriver>(driver.Id)
                    ?? throw new InvalidOperationException("Водитель отсутствует в локальной базе.");

            foreach (var issue in issues)
            {
                issue.DriverId = storedDriver?.Id;
                issue.DriverName = storedDriver?.FullName ?? string.Empty;
                issue.UpdatedAtUtc = updatedAt;
                issue.LastUploadError = string.Empty;
                connection.Update(issue);
            }
        });
    }

    private async Task UpdatePendingIssuesAsync(
        IEnumerable<int> issueIds,
        Action<SQLiteConnection, IReadOnlyList<LocalIssue>, string> update)
    {
        ArgumentNullException.ThrowIfNull(issueIds);
        ArgumentNullException.ThrowIfNull(update);

        var ids = issueIds.Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
        {
            throw new InvalidOperationException("Не выбраны выдачи для изменения.");
        }

        await InitializeAsync();

        await _database.RunInTransactionAsync(connection =>
        {
            var loadedIssues = ids
                .Select(id => connection.Find<LocalIssue>(id))
                .ToArray();

            if (loadedIssues.Any(issue => issue is null))
            {
                throw new InvalidOperationException(
                    "Одна или несколько отмеченных выдач уже удалены. Обновите список и повторите операцию.");
            }

            var updatedAt = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            update(connection, loadedIssues.Select(issue => issue!).ToArray(), updatedAt);
        });
    }

    public async Task DeletePendingIssuesAsync(IEnumerable<int> issueIds)
    {
        ArgumentNullException.ThrowIfNull(issueIds);

        var ids = issueIds.Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
        {
            throw new InvalidOperationException("Не выбраны выдачи для удаления.");
        }

        await InitializeAsync();

        await _database.RunInTransactionAsync(connection =>
        {
            var issues = ids
                .Select(id => connection.Find<LocalIssue>(id))
                .ToArray();

            if (issues.Any(issue => issue is null))
            {
                throw new InvalidOperationException(
                    "Одна или несколько отмеченных выдач уже удалены. Обновите список и повторите операцию.");
            }

            foreach (var issue in issues)
            {
                connection.Delete(issue!);
            }
        });
    }

    public async Task DeletePendingIssueAsync(int issueId)
    {
        if (issueId <= 0)
        {
            return;
        }

        await InitializeAsync();
        await _database.DeleteAsync<LocalIssue>(issueId);
    }
}
