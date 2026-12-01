using Dapper;
using ProofTrail.Data;

namespace ProofTrail.Repositories;

// Common CRUD with Dapper. Specialized repositories retain joins and business rules.
public class Repository<T>(SqlDatabase database, EntityMap<T> map) : IRepository<T> where T : class
{
    protected SqlDatabase Database { get; } = database;

    public virtual Task<T?> GetByIdAsync(int id) => QuerySingleOrDefaultAsync<T>(
        $"SELECT * FROM {map.Table} WHERE Id = @id", new { id });

    public virtual Task<List<T>> GetAllAsync() => QueryAsync<T>(
        $"SELECT * FROM {map.Table} ORDER BY Id DESC");

    public virtual async Task AddAsync(T entity)
    {
        var columns = string.Join(", ", map.InsertColumns.Select(c => $"[{c}]"));
        var values = string.Join(", ", map.InsertColumns.Select(c => $"@{c}"));
        var id = await (await Database.OpenAsync()).QuerySingleAsync<int>(
            $"INSERT INTO {map.Table} ({columns}) OUTPUT INSERTED.Id VALUES ({values})",
            entity, Database.Transaction);
        map.SetId(entity, id);
    }

    public virtual async Task<bool> UpdateAsync(T entity)
    {
        var parameters = new DynamicParameters(entity);
        parameters.Add("EntityId", map.GetId(entity));
        var assignments = string.Join(", ", map.UpdateColumns.Select(c => $"[{c}] = @{c}"));
        return await ExecuteAsync($"UPDATE {map.Table} SET {assignments} WHERE Id = @EntityId", parameters) == 1;
    }

    public virtual async Task<bool> DeleteAsync(int id) =>
        await ExecuteAsync($"DELETE FROM {map.Table} WHERE Id = @id", new { id }) == 1;

    protected async Task<List<TResult>> QueryAsync<TResult>(string sql, object? parameters = null) =>
        (await (await Database.OpenAsync()).QueryAsync<TResult>(sql, parameters, Database.Transaction)).ToList();

    protected async Task<TResult?> QuerySingleOrDefaultAsync<TResult>(string sql, object? parameters = null) =>
        await (await Database.OpenAsync()).QuerySingleOrDefaultAsync<TResult>(sql, parameters, Database.Transaction);

    protected async Task<int> ExecuteAsync(string sql, object? parameters = null) =>
        await (await Database.OpenAsync()).ExecuteAsync(sql, parameters, Database.Transaction);
}
