using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Schedule.Web.Data;

namespace Schedule.Tests.Db;

/// <summary>
/// 資料庫測試基底類別：每個測試一條連線＋一個交易，結束時撤銷，資料庫不會留下任何東西。
/// 同一個測試裡建立的所有 AppDbContext 共用該交易。
/// 注意：不要在測試裡自己 Commit。
/// </summary>
[Trait("Category", "db")]
public abstract class DbTest : IAsyncLifetime
{
    private NpgsqlConnection? _conn;
    private NpgsqlTransaction? _tx;

    /// <summary>目前模擬的登入帳號（給之後的修改歷史測試用）；null＝未登入。</summary>
    protected string? CurrentUser { get; set; }

    /// <summary>附加到之後建立的 context 的 interceptor（要在 CreateContext 之前設定）。</summary>
    protected List<IInterceptor> Interceptors { get; } = [];

    /// <summary>每個測試專屬的亂數尾碼（6 碼），組假資料代碼用。</summary>
    protected string Rnd { get; } = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    public async Task InitializeAsync()
    {
        if (!DbFixture.IsAvailable) return;
        _conn = new NpgsqlConnection(DbFixture.ConnectionString);
        await _conn.OpenAsync();
        _tx = await _conn.BeginTransactionAsync();
    }

    public async Task DisposeAsync()
    {
        if (_tx is not null) { await _tx.RollbackAsync(); await _tx.DisposeAsync(); }
        if (_conn is not null) await _conn.DisposeAsync();
    }

    /// <summary>建立加入目前交易的 AppDbContext（可多次呼叫，用來模擬不同請求）。</summary>
    protected AppDbContext CreateContext(params IInterceptor[] extra)
    {
        if (_conn is null || _tx is null) throw new InvalidOperationException("沒有資料庫連線（測試應已被略過）");
        var ob = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_conn)
            .UseSnakeCaseNamingConvention();
        var all = Interceptors.Concat(extra).ToArray();
        if (all.Length > 0) ob.AddInterceptors(all);
        var ctx = new AppDbContext(ob.Options);
        ctx.Database.UseTransaction(_tx);
        return ctx;
    }
}
