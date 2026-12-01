using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace FiscalGuard.Infrastructure.Jobs;

internal sealed class PostgresAdvisoryLock : IAsyncDisposable
{
    private readonly FiscalGuardDbContext db;
    private readonly DbConnection connection;
    private readonly long key;

    private PostgresAdvisoryLock(FiscalGuardDbContext db, DbConnection connection, long key)
    {
        this.db = db;
        this.connection = connection;
        this.key = key;
    }

    public static async Task<PostgresAdvisoryLock?> TryAcquireAsync(
        FiscalGuardDbContext db,
        long key,
        CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        var connection = db.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT pg_try_advisory_lock(@key)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "key";
        parameter.Value = key;
        command.Parameters.Add(parameter);
        var acquired = (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
        if (!acquired)
        {
            await db.Database.CloseConnectionAsync();
            return null;
        }

        return new PostgresAdvisoryLock(db, connection, key);
    }

    public async ValueTask DisposeAsync()
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT pg_advisory_unlock(@key)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "key";
        parameter.Value = key;
        command.Parameters.Add(parameter);
        await command.ExecuteScalarAsync();
        await db.Database.CloseConnectionAsync();
    }
}
