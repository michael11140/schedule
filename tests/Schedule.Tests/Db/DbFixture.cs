using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Schedule.Tests.Db;

/// <summary>
/// 資料庫測試共用設定。連線字串（不含密碼）來自 Web 專案的 appsettings.json，
/// 密碼來自 user-secrets 或環境變數（Database__Password），也可用 ConnectionStrings__Default 整串覆蓋。
/// 讀不到密碼就視為沒有資料庫：資料庫測試略過、不算失敗。連線資訊不寫進 repo、不輸出。
/// </summary>
public static class DbFixture
{
    private const string UserSecretsId = "e591775c-537c-4111-85a9-6851956c5542";

    private static readonly Lazy<string?> Resolved = new(Resolve);

    /// <summary>連線字串；null 代表讀不到（資料庫測試應略過）。</summary>
    public static string? ConnectionString => Resolved.Value;

    public static bool IsAvailable => ConnectionString is not null;

    /// <summary>連不上時的原因（不含連線字串），顯示在略過訊息裡。</summary>
    public static string? LastError { get; private set; }

    public const string SkipReason = "連不上開發資料庫（見 README 的資料庫設定），略過資料庫測試";

    private static string? Resolve()
    {
        var webDir = FindWebProjectDir();
        var cfg = new ConfigurationBuilder();
        if (webDir is not null)
        {
            cfg.AddJsonFile(Path.Combine(webDir, "appsettings.json"), optional: true);
            cfg.AddJsonFile(Path.Combine(webDir, "appsettings.Development.json"), optional: true);
        }
        cfg.AddUserSecrets(UserSecretsId, reloadOnChange: false);
        cfg.AddEnvironmentVariables();
        var root = cfg.Build();

        var conn = root.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(conn)) return null;
        var csb = new NpgsqlConnectionStringBuilder(conn);
        var pwd = root["Database:Password"];
        if (!string.IsNullOrEmpty(pwd)) csb.Password = pwd;
        csb.Timeout = 3;
        // 跟 Program.cs 一樣：沒有密碼也照樣試（本機可能設成不用密碼）；連得上才跑資料庫測試
        try
        {
            using var c = new NpgsqlConnection(csb.ConnectionString);
            c.Open();
        }
        catch (Exception ex) { LastError = ex.GetType().Name + ": " + ex.Message; return null; }
        return csb.ConnectionString;
    }

    private static string? FindWebProjectDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "src", "Schedule.Web");
            if (File.Exists(Path.Combine(p, "appsettings.json"))) return p;
        }
        return null;
    }
}

/// <summary>資料庫測試用：沒有連線設定時自動略過。</summary>
public sealed class DbFactAttribute : FactAttribute
{
    public DbFactAttribute()
    {
        if (!DbFixture.IsAvailable) Skip = $"{DbFixture.SkipReason}（{DbFixture.LastError ?? "沒有連線字串"}）";
    }
}
