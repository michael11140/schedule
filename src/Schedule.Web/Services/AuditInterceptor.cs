using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Services;

/// <summary>
/// 修改歷史：只記有 <see cref="IAudited"/> 標記的實體（白名單），新增、修改、刪除都寫一筆 audit_logs。
/// 流程：SavingChanges 收集變動（沒有交易就自己開一個）→ 資料寫入 →
/// SavedChanges 在同一個交易寫 audit_logs 再提交；寫入失敗時一起撤銷，所以資料與歷史不會只有一邊成功。
/// audit_logs 用原生 SQL 直接寫，不經過 EF 變更追蹤，所以不會再觸發自己。
/// </summary>
public class AuditInterceptor(IAuditScope scope) : SaveChangesInterceptor
{
    private sealed record Item(
        object Entity, string Table, string Action, string? Key,
        Dictionary<string, object?>? Before, Dictionary<string, object?>? After, Dictionary<string, object?> Full);

    private sealed class State(List<Item> items, IDbContextTransaction? ownTx)
    {
        public List<Item> Items { get; } = items;
        public IDbContextTransaction? OwnTx { get; } = ownTx;
    }

    private readonly ConditionalWeakTable<DbContext, State> _states = new();

    // ---- SavingChanges：收集變動、必要時開交易 ----

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } ctx && Collect(ctx) is { Count: > 0 } items)
            Remember(ctx, items, ctx.Database.CurrentTransaction is null ? ctx.Database.BeginTransaction() : null);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } ctx && Collect(ctx) is { Count: > 0 } items)
            Remember(ctx, items, ctx.Database.CurrentTransaction is null
                ? await ctx.Database.BeginTransactionAsync(cancellationToken) : null);
        return result;
    }

    private void Remember(DbContext ctx, List<Item> items, IDbContextTransaction? own)
    {
        _states.Remove(ctx);
        _states.Add(ctx, new State(items, own));
    }

    // ---- SavedChanges：同一個交易寫 audit_logs，再提交 ----

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (eventData.Context is { } ctx && Take(ctx) is { } st)
        {
            try
            {
                WriteAsync(ctx, st, CancellationToken.None).GetAwaiter().GetResult();
                st.OwnTx?.Commit();
            }
            catch { st.OwnTx?.Rollback(); throw; }
            finally { st.OwnTx?.Dispose(); }
        }
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } ctx && Take(ctx) is { } st)
        {
            try
            {
                await WriteAsync(ctx, st, cancellationToken);
                if (st.OwnTx is not null) await st.OwnTx.CommitAsync(cancellationToken);
            }
            catch
            {
                if (st.OwnTx is not null) await st.OwnTx.RollbackAsync(CancellationToken.None);
                throw;
            }
            finally { if (st.OwnTx is not null) await st.OwnTx.DisposeAsync(); }
        }
        return result;
    }

    // ---- SaveChangesFailed：自己開的交易要撤銷（外面的交易由外面決定） ----

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (eventData.Context is { } ctx && Take(ctx) is { OwnTx: { } tx }) { tx.Rollback(); tx.Dispose(); }
    }

    public override async Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } ctx && Take(ctx) is { OwnTx: { } tx })
        {
            await tx.RollbackAsync(CancellationToken.None);
            await tx.DisposeAsync();
        }
    }

    private State? Take(DbContext ctx)
    {
        if (!_states.TryGetValue(ctx, out var st)) return null;
        _states.Remove(ctx);
        return st;
    }

    // ---- 收集 ----

    private List<Item>? Collect(DbContext ctx)
    {
        if (scope.IsSuppressed) return null;
        ctx.ChangeTracker.DetectChanges();
        var items = new List<Item>();
        foreach (var e in ctx.ChangeTracker.Entries().Where(e => e.Entity is IAudited
                     && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList())
        {
            var table = e.Metadata.GetTableName()!;
            switch (e.State)
            {
                case EntityState.Added:
                    items.Add(new Item(e.Entity, table, "C", null, null, null, []));
                    break;
                case EntityState.Modified:
                {
                    var before = Values(e, original: true);
                    var after = Values(e, original: false);
                    var diff = AuditDiff.Build(before, after);
                    if (diff is null) break;   // 沒有真的變（或只有 UpdatedAt 變）就不記
                    items.Add(new Item(e.Entity, table, "U", KeyOf(e), diff.Value.Before, diff.Value.After, AuditDiff.Snapshot(after)));
                    break;
                }
                case EntityState.Deleted:
                {
                    var before = AuditDiff.Snapshot(Values(e, original: true));
                    items.Add(new Item(e.Entity, table, "D", KeyOf(e), before, null, before));
                    break;
                }
            }
        }
        return items;
    }

    /// <summary>只取標量屬性（導覽屬性不在 Properties 裡），欄位名用資料庫欄位名。</summary>
    private static Dictionary<string, object?> Values(EntityEntry e, bool original) =>
        e.Properties.ToDictionary(p => p.Metadata.GetColumnName(), p => original ? p.OriginalValue : p.CurrentValue);

    private static string KeyOf(EntityEntry e) =>
        AuditDiff.KeyOf(e.Metadata.FindPrimaryKey()!.Properties.Select(p => e.Property(p.Name).CurrentValue));

    // ---- 寫入 audit_logs ----

    private async Task WriteAsync(DbContext ctx, State st, CancellationToken ct)
    {
        var conn = (NpgsqlConnection)ctx.Database.GetDbConnection();
        var tx = (NpgsqlTransaction)ctx.Database.CurrentTransaction!.GetDbTransaction();
        var names = new Dictionary<string, string?>();
        var user = scope.UserName;

        // 主檔的名稱（找不到就用代碼）；表名、欄名是程式裡的常數
        async Task<string?> NameOf(string table, string keyColumn, string? code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            await using var q = new NpgsqlCommand($"SELECT name FROM {table} WHERE {keyColumn} = @c", conn, tx);
            q.Parameters.AddWithValue("c", code);
            return await q.ExecuteScalarAsync(ct) as string ?? code;
        }

        foreach (var it in st.Items)
        {
            var key = it.Key;
            var before = it.Before;
            var after = it.After;
            var full = it.Full;
            if (it.Action == "C")
            {
                // 新增：這時 serial 主鍵才有值
                var entry = ctx.Entry(it.Entity);
                full = AuditDiff.Snapshot(Values(entry, original: false));
                after = full;
                key = KeyOf(entry);
            }

            string? empName = null;
            if (full.TryGetValue("emp_no", out var emp) && emp is string empNo)
            {
                if (!names.TryGetValue(empNo, out empName))
                {
                    await using var q = new NpgsqlCommand("SELECT name FROM employees WHERE emp_no = @e", conn, tx);
                    q.Parameters.AddWithValue("e", empNo);
                    names[empNo] = empName = await q.ExecuteScalarAsync(ct) as string;
                }
            }

            string? taskLabel = null;
            if (it.Table == "tasks")
                taskLabel = AuditDiff.JoinNames(
                    await NameOf("lines", "code", full.GetValueOrDefault("line_code") as string),
                    await NameOf("equipments", "code", full.GetValueOrDefault("equipment_code") as string),
                    await NameOf("task_items", "code", full.GetValueOrDefault("item_code") as string));

            await using var cmd = new NpgsqlCommand(
                "INSERT INTO audit_logs (\"at\", username, table_name, record_key, action, display, \"before\", \"after\") " +
                "VALUES (clock_timestamp(), @u, @t, @k, @a, @d, @b, @af)", conn, tx);
            cmd.Parameters.AddWithValue("u", user);
            cmd.Parameters.AddWithValue("t", it.Table);
            cmd.Parameters.AddWithValue("k", key!);
            cmd.Parameters.AddWithValue("a", it.Action);
            cmd.Parameters.AddWithValue("d", AuditDiff.Display(it.Table, full, empName, taskLabel));
            cmd.Parameters.Add(new NpgsqlParameter("b", NpgsqlDbType.Jsonb) { Value = (object?)(before is null ? null : AuditDiff.ToJson(before)) ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("af", NpgsqlDbType.Jsonb) { Value = (object?)(after is null ? null : AuditDiff.ToJson(after)) ?? DBNull.Value });
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }
}
