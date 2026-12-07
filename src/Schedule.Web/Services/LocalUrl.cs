namespace Schedule.Web.Services;

/// <summary>語言切換用的小工具：只接受站內網址、只接受支援的語言。</summary>
public static class LocalUrl
{
    public static readonly string[] SupportedCultures = ["zh-TW", "en"];

    /// <summary>returnUrl 是站內相對路徑才原樣回傳，否則回 "/"。擋掉 //host、/\host、http://… 等外部網址。</summary>
    public static string Safe(string? returnUrl)
    {
        if (string.IsNullOrEmpty(returnUrl) || returnUrl[0] != '/') return "/";
        if (returnUrl.Length > 1 && (returnUrl[1] == '/' || returnUrl[1] == '\\')) return "/";
        foreach (var c in returnUrl) if (char.IsControl(c)) return "/";
        return returnUrl;
    }

    /// <summary>傳回支援的語言代碼（忽略大小寫，回標準寫法）；不支援回 null。</summary>
    public static string? NormalizeCulture(string? culture)
        => SupportedCultures.FirstOrDefault(c => string.Equals(c, culture, StringComparison.OrdinalIgnoreCase));
}
