using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit.Abstractions;

namespace Schedule.Tests;

/// <summary>
/// 多語言檢查：
/// (a) 程式裡 L["…"]、JS t('…') 用到的 key，en.resx 都要有。
/// (b) 字串常值／HTML 文字裡的中文都要被 L[...]／t(...) 包住（沒包住的不會被翻譯）。
/// 只對「已完成範圍」內的檔案失敗；每做完一批就把路徑加進 <see cref="DoneScopes"/>，T6e 改成全部。
/// 某一行確定不用翻（例如語言名稱、日期格式）：該行加 <c>@* i18n-skip *@</c> 或 <c>// i18n-skip</c>。
/// </summary>
public class UntranslatedStringsTests(ITestOutputHelper output)
{
    /// <summary>已完成範圍（相對於 src/Schedule.Web、用 / 分隔的路徑前綴）。T6e 改成全部。</summary>
    static readonly string[] DoneScopes =
    [
        "Views/Shared/",
        "Views/Home/",
        "Views/Today/",
        "Views/Account/",
        "Views/Leave/",
        "Views/Overtime/",
        "Views/Tasks/",
        "Views/Schedule/",
        "Views/Stats/",
        "Areas/",
        "Controllers/",
        "Services/",
        "Navigation/",
        "Data/",
        "Program.cs",
        "SharedResource.cs",
        "Views/_ViewStart",
        "Views/_ViewImports",
    ];

    static bool InScope(string rel) => DoneScopes.Any(p => rel.StartsWith(p, StringComparison.Ordinal));

    // ---------- 實際檢查 ----------

    [Fact]
    public void 範圍內用到的翻譯key都在en_resx()
    {
        var resx = LoadResxKeys();
        var missing = new List<string>();
        foreach (var (rel, text) in ScanFiles().Where(f => InScope(f.Rel)))
            foreach (var k in I18nScanner.FindKeys(text, I18nScanner.KindOf(rel)))
                if (!resx.Contains(k.Text)) missing.Add($"{rel}:{k.Line}: {k.Text}");
        Assert.True(missing.Count == 0,
            $"en.resx 缺少 {missing.Count} 個 key（請補在 Resources/SharedResource.en.resx）：\n" + string.Join("\n", missing));
    }

    [Fact]
    public void 範圍內的中文都被L或t包住()
    {
        var bad = new List<string>();
        foreach (var (rel, text) in ScanFiles().Where(f => InScope(f.Rel)))
            foreach (var h in I18nScanner.FindUnwrapped(text, I18nScanner.KindOf(rel)))
                bad.Add($"{rel}:{h.Line}: {h.Text}");
        Assert.True(bad.Count == 0,
            $"有 {bad.Count} 行中文沒用 L[\"…\"]／t('…') 包住（確定不用翻的行加 i18n-skip）：\n" + string.Join("\n", bad));
    }

    /// <summary>永遠通過，只印出「全部檔案」的未包住筆數（依資料夾），給後面批次參考。</summary>
    [Fact]
    public void 報告_全部檔案的未包住筆數()
    {
        var all = new List<(string Rel, int Line, string Text)>();
        var missingKeys = new List<string>();
        var resx = LoadResxKeys();
        foreach (var (rel, text) in ScanFiles())
        {
            var kind = I18nScanner.KindOf(rel);
            all.AddRange(I18nScanner.FindUnwrapped(text, kind).Select(h => (rel, h.Line, h.Text)));
            missingKeys.AddRange(I18nScanner.FindKeys(text, kind).Where(k => !resx.Contains(k.Text)).Select(k => $"{rel}:{k.Line}: {k.Text}"));
        }
        foreach (var g in all.GroupBy(h => Folder(h.Rel)).OrderBy(g => g.Key, StringComparer.Ordinal))
            output.WriteLine($"{g.Key}: {g.Count()}");
        output.WriteLine($"合計未包住：{all.Count}；全部檔案缺 resx 的 key：{missingKeys.Count}");
        foreach (var m in missingKeys) output.WriteLine("缺 key  " + m);
    }

    static string Folder(string rel)
    {
        var parts = rel.Split('/');
        // Areas/Admin/Views/Xxx/... 取前四層；其餘取前兩層（Views/Today、Controllers、wwwroot/js…）
        var n = parts[0] == "Areas" ? Math.Min(4, parts.Length - 1) : Math.Min(2, parts.Length - 1);
        return n <= 0 ? "(根目錄)" : string.Join("/", parts.Take(n));
    }

    // ---------- 掃描器規則 ----------

    [Fact]
    public void 規則_有包L的中文不算未包住()
    {
        Assert.Empty(I18nScanner.FindUnwrapped("<p>@L[\"還沒有班表\"]</p>", I18nScanner.Kind.Razor));
        Assert.Empty(I18nScanner.FindUnwrapped("<p>@L[\"{0} 在 {1}\", a, b]</p>", I18nScanner.Kind.Razor));
        Assert.Empty(I18nScanner.FindUnwrapped("var s = L[@\"逐字\"\"字串\"];", I18nScanner.Kind.CSharp));
    }

    [Fact]
    public void 規則_沒包的中文列出行號()
    {
        var hits = I18nScanner.FindUnwrapped("<p>ok</p>\n<p>未包住</p>\n<p>@L[\"已包\"]</p>", I18nScanner.Kind.Razor);
        var h = Assert.Single(hits);
        Assert.Equal(2, h.Line);
        Assert.Equal("<p>未包住</p>", h.Text);
    }

    [Fact]
    public void 規則_同一行包住的和沒包的混在一起仍會抓到()
    {
        Assert.Single(I18nScanner.FindUnwrapped("<p>@L[\"已包\"] 沒包</p>", I18nScanner.Kind.Razor));
        Assert.Single(I18nScanner.FindUnwrapped("var t = $\"{L[\"休息\"]} 沒包\";", I18nScanner.Kind.CSharp));
    }

    [Fact]
    public void 規則_各種註解不算()
    {
        Assert.Empty(I18nScanner.FindUnwrapped("var a = 1; // 中文註解", I18nScanner.Kind.CSharp));
        Assert.Empty(I18nScanner.FindUnwrapped("/// <summary>中文說明</summary>", I18nScanner.Kind.CSharp));
        Assert.Empty(I18nScanner.FindUnwrapped("/* 第一行\n 第二行中文 */ var a = 1;", I18nScanner.Kind.CSharp));
        Assert.Empty(I18nScanner.FindUnwrapped("@* 中文註解 *@\n<p>x</p>", I18nScanner.Kind.Razor));
        Assert.Empty(I18nScanner.FindUnwrapped("@*\n多行\n中文\n*@", I18nScanner.Kind.Razor));
        Assert.Empty(I18nScanner.FindUnwrapped("<!-- 中文 -->", I18nScanner.Kind.Razor));
        Assert.Empty(I18nScanner.FindUnwrapped("@{\n    // 中文註解\n}", I18nScanner.Kind.Razor));
        Assert.Empty(I18nScanner.FindUnwrapped("let a = 1; // 中文註解", I18nScanner.Kind.JavaScript));
    }

    [Fact]
    public void 規則_字串裡的雙斜線不是註解()
    {
        var hits = I18nScanner.FindUnwrapped("var s = \"a//b 中文\";", I18nScanner.Kind.CSharp);
        Assert.Single(hits);
        Assert.Single(I18nScanner.FindUnwrapped("var s = \"/* 中文 */\";", I18nScanner.Kind.CSharp));
    }

    [Fact]
    public void 規則_註解後面換行的中文仍要抓()
    {
        var hits = I18nScanner.FindUnwrapped("// 註解\nvar s = \"中文\";", I18nScanner.Kind.CSharp);
        Assert.Equal(2, Assert.Single(hits).Line);
    }

    [Fact]
    public void 規則_i18n_skip的行跳過()
    {
        Assert.Empty(I18nScanner.FindUnwrapped("<option>中文</option> @* i18n-skip：語言名稱 *@", I18nScanner.Kind.Razor));
        Assert.Empty(I18nScanner.FindUnwrapped("var s = \"中文\"; // i18n-skip", I18nScanner.Kind.CSharp));
        Assert.Empty(I18nScanner.FindUnwrapped("const s = '中文'; // i18n-skip", I18nScanner.Kind.JavaScript));
        // 只跳過那一行
        Assert.Single(I18nScanner.FindUnwrapped("var a = \"中文\"; // i18n-skip\nvar b = \"中文\";", I18nScanner.Kind.CSharp));
    }

    [Fact]
    public void 規則_DataAnnotations的文字視為已包_但key要在resx()
    {
        const string code = "[Display(Name = \"帳號\")]\n[Required(ErrorMessage = \"請填{0}\")]\npublic string U { get; set; }";
        Assert.Empty(I18nScanner.FindUnwrapped(code, I18nScanner.Kind.CSharp));
        var keys = I18nScanner.FindKeys(code, I18nScanner.Kind.CSharp);
        Assert.Equal(["帳號", "請填{0}"], keys.Select(k => k.Text));
        Assert.Equal([1, 2], keys.Select(k => k.Line));
    }

    [Fact]
    public void 規則_不是DataAnnotations的中文屬性仍要抓()
    {
        Assert.Single(I18nScanner.FindUnwrapped("[Obsolete(\"中文\")]\nclass A {}", I18nScanner.Kind.CSharp));
    }

    [Fact]
    public void 規則_L的key含逐字字串和參數()
    {
        var keys = I18nScanner.FindKeys("<p>@L[\"{0} 在 {1} 還沒有班表\", a, b]</p>\n@L[@\"他說\"\"好\"\"\"]", I18nScanner.Kind.Razor);
        Assert.Equal(["{0} 在 {1} 還沒有班表", "他說\"好\""], keys.Select(k => k.Text));
        Assert.Equal([1, 2], keys.Select(k => k.Line));
    }

    [Fact]
    public void 規則_註解裡的L不算()
    {
        Assert.Empty(I18nScanner.FindKeys("// L[\"註解\"]\n@* L[\"註解2\"] *@", I18nScanner.Kind.Razor));
    }

    [Fact]
    public void 規則_JS的t包住和key()
    {
        const string js = "const a = t('確認刪除');\nconst b = t(\"共 {0} 筆\", n);\nconst c = x.t('不算');\nconst d = '沒包';";
        var hits = I18nScanner.FindUnwrapped(js, I18nScanner.Kind.JavaScript);
        Assert.Equal([3, 4], hits.Select(h => h.Line));
        Assert.Equal(["確認刪除", "共 {0} 筆"], I18nScanner.FindKeys(js, I18nScanner.Kind.JavaScript).Select(k => k.Text));
    }

    [Fact]
    public void 規則_沒有中文就不報()
    {
        Assert.Empty(I18nScanner.FindUnwrapped("<p>Error.</p>\nvar s = \"abc\";", I18nScanner.Kind.Razor));
        Assert.Empty(I18nScanner.FindUnwrapped("⋯ 🔒 ＋ －", I18nScanner.Kind.Razor));
    }

    // ---------- 檔案蒐集 ----------

    static string WebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "Schedule.Web", "Schedule.Web.csproj")))
            dir = dir.Parent;
        Assert.True(dir is not null, "找不到 src/Schedule.Web");
        return Path.Combine(dir!.FullName, "src", "Schedule.Web");
    }

    static HashSet<string> LoadResxKeys() =>
        XDocument.Load(Path.Combine(WebRoot(), "Resources", "SharedResource.en.resx"))
            .Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToHashSet(StringComparer.Ordinal);

    static IEnumerable<(string Rel, string Text)> ScanFiles()
    {
        var root = WebRoot();
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, path).Replace('\\', '/');
            var segs = rel.Split('/');
            if (segs.Any(s => s is "obj" or "bin" or "Migrations" or "lib")) continue;
            var ext = Path.GetExtension(rel);
            var ok = ext is ".cshtml" or ".cs" || (ext == ".js" && rel.StartsWith("wwwroot/js/", StringComparison.Ordinal));
            if (!ok) continue;
            yield return (rel, File.ReadAllText(path, Encoding.UTF8));
        }
    }
}

/// <summary>掃描器：找出翻譯 key，以及沒被 L[...]／t(...) 包住的中文。</summary>
public static class I18nScanner
{
    public enum Kind { Razor, CSharp, JavaScript }

    public readonly record struct Hit(int Line, string Text);

    public static Kind KindOf(string path) => Path.GetExtension(path) switch
    {
        ".cshtml" => Kind.Razor,
        ".js" => Kind.JavaScript,
        _ => Kind.CSharp,
    };

    static readonly Regex Cjk = new(@"[㐀-䶿一-鿿豈-﫿]", RegexOptions.Compiled);
    static readonly Regex SkipMark = new(@"(@\*\s*|//\s*)i18n-skip", RegexOptions.Compiled);

    // L["…"]／L[@"…"]（key 是第一個引數）
    static readonly Regex LKey = new(@"(?<![\w.])L\[\s*(?:@""(?<v>(?:[^""]|"""")*)""|""(?<s>(?:[^""\\\r\n]|\\.)*)"")", RegexOptions.Compiled);
    // t('…')／t("…")（不含 x.t(...)、cost(...) 這類）
    static readonly Regex JsKey = new(@"(?<![\w.$])t\(\s*(?:'(?<s>(?:[^'\\\r\n]|\\.)*)'|""(?<s>(?:[^""\\\r\n]|\\.)*)"")", RegexOptions.Compiled);
    // DataAnnotations 屬性（會經 DataAnnotationsLocalization 翻譯）：[Display(Name = "…")]、[Required(ErrorMessage = "…")]…
    static readonly Regex AnnotationAttr = new(@"\[[^\]\r\n]*\b(?:Display|Required|StringLength|Range|RegularExpression|Compare|MaxLength|MinLength)\b[^\]\r\n]*\]", RegexOptions.Compiled);
    static readonly Regex AnnotationText = new(@"\b(?:Name|ShortName|Description|Prompt|GroupName|ErrorMessage)\s*=\s*""(?<s>(?:[^""\\\r\n]|\\.)*)""", RegexOptions.Compiled);

    /// <summary>程式裡用到的翻譯 key（已排除註解）與所在行。DataAnnotations 屬性的中文文字也算 key。</summary>
    public static IReadOnlyList<Hit> FindKeys(string text, Kind kind)
    {
        var s = StripComments(text, kind);
        var list = new List<Hit>();
        if (kind == Kind.JavaScript)
        {
            foreach (Match m in JsKey.Matches(s)) list.Add(new Hit(LineOf(s, m.Index), Unescape(m.Groups["s"].Value)));
        }
        else
        {
            foreach (Match m in LKey.Matches(s))
                list.Add(new Hit(LineOf(s, m.Index), m.Groups["v"].Success ? m.Groups["v"].Value.Replace("\"\"", "\"") : Unescape(m.Groups["s"].Value)));
            if (kind == Kind.CSharp)
                foreach (Match a in AnnotationAttr.Matches(s))
                    foreach (Match t in AnnotationText.Matches(a.Value))
                        if (Cjk.IsMatch(t.Groups["s"].Value))
                            list.Add(new Hit(LineOf(s, a.Index), Unescape(t.Groups["s"].Value)));
        }
        return list.OrderBy(h => h.Line).ToList();
    }

    /// <summary>還有中文、卻沒被 L[...]／t(...)（或 DataAnnotations 屬性）包住的行。</summary>
    public static IReadOnlyList<Hit> FindUnwrapped(string text, Kind kind)
    {
        var skip = text.Split('\n').Select(l => SkipMark.IsMatch(l)).ToArray();
        var s = StripComments(text, kind);
        // 把已包住的字串常值拿掉（保留換行，行號才不會跑掉）
        var keyRegex = kind == Kind.JavaScript ? JsKey : LKey;
        s = keyRegex.Replace(s, m => BlankKeep(m.Value, m.Groups["v"].Success ? m.Groups["v"] : m.Groups["s"], m));
        if (kind == Kind.CSharp)
            s = AnnotationAttr.Replace(s, a => AnnotationText.Replace(a.Value, t => BlankKeep(t.Value, t.Groups["s"], t)));
        var lines = s.Split('\n');
        var orig = text.Split('\n');
        var hits = new List<Hit>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (!Cjk.IsMatch(lines[i]) || (i < skip.Length && skip[i])) continue;
            hits.Add(new Hit(i + 1, (i < orig.Length ? orig[i] : lines[i]).Trim()));
        }
        return hits;
    }

    // 把 match 裡 group 的內容清掉（保留換行）
    static string BlankKeep(string whole, Group g, Match m)
    {
        var start = g.Index - m.Index;
        var inner = g.Value;
        return whole[..start] + new string('\n', inner.Count(c => c == '\n')) + whole[(start + inner.Length)..];
    }

    static string Unescape(string v) => v.Replace("\\\"", "\"").Replace("\\'", "'").Replace("\\\\", "\\");

    static int LineOf(string s, int index)
    {
        var n = 1;
        for (var i = 0; i < index && i < s.Length; i++) if (s[i] == '\n') n++;
        return n;
    }

    /// <summary>把註解換成空白（保留換行）：<c>//</c>、<c>///</c>、<c>/* */</c>，Razor 另含 <c>@* *@</c>、<c>&lt;!-- --&gt;</c>。字串裡的不算註解。</summary>
    public static string StripComments(string text, Kind kind)
    {
        var sb = new StringBuilder(text.Length);
        var i = 0;
        var n = text.Length;
        char Blank(char c) => c is '\n' or '\r' ? c : ' ';
        while (i < n)
        {
            var c = text[i];
            var next = i + 1 < n ? text[i + 1] : '\0';

            if (kind == Kind.Razor && c == '@' && next == '*')
            {
                var end = text.IndexOf("*@", i + 2, StringComparison.Ordinal);
                end = end < 0 ? n : end + 2;
                for (; i < end; i++) sb.Append(Blank(text[i]));
                continue;
            }
            if (kind == Kind.Razor && string.CompareOrdinal(text, i, "<!--", 0, 4) == 0)
            {
                var end = text.IndexOf("-->", i + 4, StringComparison.Ordinal);
                end = end < 0 ? n : end + 3;
                for (; i < end; i++) sb.Append(Blank(text[i]));
                continue;
            }
            if (c == '/' && next == '*')
            {
                var end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? n : end + 2;
                for (; i < end; i++) sb.Append(Blank(text[i]));
                continue;
            }
            if (c == '/' && next == '/' && !(i > 0 && text[i - 1] == ':'))
            {
                while (i < n && text[i] != '\n') sb.Append(Blank(text[i++]));
                continue;
            }
            // 逐字字串 @"…"、$@"…"、@$"…"（只在 C# 程式；可跨行，"" 是引號）
            if (kind == Kind.CSharp && IsVerbatimStart(text, i, out var skip))
            {
                sb.Append(text, i, skip);
                i += skip;
                while (i < n)
                {
                    if (text[i] == '"' && i + 1 < n && text[i + 1] == '"') { sb.Append("\"\""); i += 2; continue; }
                    if (text[i] == '"') { sb.Append('"'); i++; break; }
                    sb.Append(text[i++]);
                }
                continue;
            }
            // 一般字串：到同一行的結尾引號為止（引號沒成對時，換行就結束，避免整份檔案都被誤判）
            if (c == '"' || (kind == Kind.JavaScript && (c == '\'' || c == '`')))
            {
                var q = c;
                sb.Append(c);
                i++;
                while (i < n && text[i] != '\n')
                {
                    if (text[i] == '\\' && i + 1 < n && text[i + 1] != '\n') { sb.Append(text[i]).Append(text[i + 1]); i += 2; continue; }
                    if (text[i] == q) { sb.Append(q); i++; break; }
                    sb.Append(text[i++]);
                }
                continue;
            }
            // C# 字元常值 '"'、'\''
            if (kind == Kind.CSharp && c == '\'')
            {
                var end = i + 1;
                if (end < n && text[end] == '\\') end++;
                end += 2; // 一個字元＋結尾的 '
                if (end <= n && text[end - 1] == '\'')
                {
                    sb.Append(text, i, end - i);
                    i = end;
                    continue;
                }
            }
            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    static bool IsVerbatimStart(string t, int i, out int length)
    {
        length = 0;
        if (i + 1 < t.Length && t[i] == '@' && t[i + 1] == '"') length = 2;
        else if (i + 2 < t.Length && ((t[i] == '$' && t[i + 1] == '@') || (t[i] == '@' && t[i + 1] == '$')) && t[i + 2] == '"') length = 3;
        return length > 0;
    }
}
