using Dapper;
using Microsoft.Data.SqlClient;
namespace ProofTrail.Data;

public static class DatabaseSetup
{
    public static async Task InitializeAsync(SqlDatabase database, CancellationToken ct = default, bool createIfMissing = true)
    {
        var settings = new SqlConnectionStringBuilder(database.ConnectionString);
        var name = settings.InitialCatalog;
        if (string.IsNullOrWhiteSpace(name) || new[] { "master", "model", "msdb", "tempdb" }.Contains(name, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Specify a separate application database, such as ProofTrailDb.");
        try { await database.OpenAsync(ct); }
        catch(SqlException ex) when(createIfMissing && ex.Errors.Cast<SqlError>().Any(error=>error.Number==4060))
        {
            // Existing Azure SQL databases are contacted directly, without opening master.
            settings.InitialCatalog = "master";
            await using var master = new SqlConnection(settings.ConnectionString);
            await master.OpenAsync(ct);
            if(await master.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM sys.databases WHERE name=@name",new{name},cancellationToken:ct))==0)
                await master.ExecuteAsync(new CommandDefinition(
                    $"CREATE DATABASE [{name.Replace("]", "]]")}]",commandTimeout:60,cancellationToken:ct));
        }
        using var stream = typeof(DatabaseSetup).Assembly.GetManifestResourceStream("ProofTrail.Data.Schema.sql")
            ?? throw new InvalidOperationException("Schema.sql embedded resource missing.");
        using var reader = new StreamReader(stream);
        var sql = await reader.ReadToEndAsync(ct);
        await database.BeginAsync();
        try
        {
            var connection = await database.OpenAsync(ct);
            await connection.ExecuteAsync(new CommandDefinition("""
                DECLARE @r int;
                EXEC @r=sys.sp_getapplock @Resource='ProofTrail:Schema',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=30000;
                IF @r<0 THROW 50003,'Schema upgrade is busy. Retry startup.',1;
                IF COL_LENGTH('dbo.AuditLogs','OccurredAt') IS NOT NULL AND COL_LENGTH('dbo.AuditLogs','Hash') IS NULL
                BEGIN
                    IF OBJECT_ID('dbo.LegacyAuditLogs','U') IS NOT NULL
                        THROW 50004,'Legacy audit archive already exists. Review before upgrading.',1;
                    EXEC sys.sp_rename N'dbo.AuditLogs', N'LegacyAuditLogs';
                END;
                """,transaction:database.Transaction,cancellationToken:ct));
            await connection.ExecuteAsync(new CommandDefinition(sql, transaction: database.Transaction,
                commandTimeout:120, cancellationToken:ct));
            await database.CommitAsync();
        }
        catch { await database.RollbackAsync(); throw; }
    }
}
