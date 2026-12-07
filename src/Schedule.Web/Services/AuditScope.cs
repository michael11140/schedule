namespace Schedule.Web.Services;

/// <summary>
/// 修改歷史的範圍控制：Suppress() 之內的資料異動不逐筆記進修改歷史（例如產生班表時批次寫入每日休息）。
/// 這裡是不做事的暫時版本（branch A 的修改歷史合併後以它的為準）。
/// </summary>
public interface IAuditScope
{
    /// <summary>進入「不記修改歷史」的範圍；Dispose 時離開。</summary>
    IDisposable Suppress();

    bool IsSuppressed { get; }
}

public class AuditScope : IAuditScope
{
    public bool IsSuppressed => false;

    public IDisposable Suppress() => NoopDisposable.Instance;

    private sealed class NoopDisposable : IDisposable
    {
        public static readonly NoopDisposable Instance = new();
        public void Dispose() { }
    }
}
