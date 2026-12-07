namespace Schedule.Web.Services;

/// <summary>
/// 修改歷史的範圍控制（每個請求一份）。批次寫入（例如產生班表）用 <see cref="Suppress"/> 暫時關閉逐筆紀錄，
/// 改由呼叫端自己寫一筆摘要。
/// </summary>
public interface IAuditScope
{
    /// <summary>目前是否暫停逐筆紀錄。</summary>
    bool IsSuppressed { get; }

    /// <summary>暫停逐筆紀錄，直到回傳的物件被 Dispose（可以巢狀）。</summary>
    IDisposable Suppress();

    /// <summary>目前的操作者帳號；沒有登入者（背景作業、系統自動）是 system。</summary>
    string UserName { get; }
}

public class AuditScope(Func<string?>? currentUser = null) : IAuditScope
{
    public const string SystemUser = "system";

    private int _depth;

    public bool IsSuppressed => _depth > 0;

    public string UserName => currentUser?.Invoke() is { Length: > 0 } n ? n : SystemUser;

    public IDisposable Suppress()
    {
        _depth++;
        return new Releaser(this);
    }

    private sealed class Releaser(AuditScope owner) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done) return;
            _done = true;
            owner._depth--;
        }
    }
}
