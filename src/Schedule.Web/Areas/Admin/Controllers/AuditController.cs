using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Areas.Admin.Controllers;

public record AuditChange(string Field, string? Before, string? After);
public record AuditRow(AuditLog Log, List<AuditChange> Changes);

public class AuditPageModel
{
    public const int PageSize = 50;

    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public string? User { get; init; }
    public string? Table { get; init; }
    public int Page { get; init; }
    public int TotalPages { get; init; }
    public int TotalCount { get; init; }
    public List<AuditRow> Rows { get; init; } = [];
    public List<string> Users { get; init; } = [];

    /// <summary>資料種類（資料表名 → 中文原文，畫面用 L[] 翻譯）。</summary>
    public static readonly (string Table, string Label)[] Tables =
    [
        ("overtimes", "加班"), ("leaves", "請假"), ("tasks", "工作安排"), ("task_assignees", "工作人員"), // i18n-skip：畫面用 L[label]
        ("daily_notes", "每日備註"), ("attendances", "出勤"), ("daily_breaks", "每日休息"), // i18n-skip：畫面用 L[label]
    ];
}

/// <summary>設定 → 修改歷史：誰在什麼時候對哪一筆資料做了什麼（只能看，不能改）。</summary>
[Area("Admin"), Authorize(Policy = Roles.AdminPolicy)]
public class AuditController(AppDbContext db) : Controller
{
    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, string? user, string? table, int page = 1)
    {
        var q = db.AuditLogs.AsNoTracking().AsQueryable();
        // 日期以本機時區的一天計算（At 存的是 UTC）
        if (from is { } f) q = q.Where(a => a.At >= LocalStart(f));
        if (to is { } t) q = q.Where(a => a.At < LocalStart(t.AddDays(1)));
        if (!string.IsNullOrWhiteSpace(user)) q = q.Where(a => a.Username == user);
        if (!string.IsNullOrWhiteSpace(table)) q = q.Where(a => a.TableName == table);

        var total = await q.CountAsync();
        var pages = Math.Max(1, (total + AuditPageModel.PageSize - 1) / AuditPageModel.PageSize);
        page = Math.Clamp(page, 1, pages);
        var logs = await q.OrderByDescending(a => a.At).ThenByDescending(a => a.Id)
            .Skip((page - 1) * AuditPageModel.PageSize).Take(AuditPageModel.PageSize).ToListAsync();

        return View(new AuditPageModel
        {
            From = from, To = to, User = user, Table = table,
            Page = page, TotalPages = pages, TotalCount = total,
            Rows = logs.Select(l => new AuditRow(l, Changes(l))).ToList(),
            Users = await db.AuditLogs.AsNoTracking().Select(a => a.Username).Distinct().OrderBy(n => n).ToListAsync()
        });
    }

    private static DateTime LocalStart(DateOnly d) =>
        TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), TimeZoneInfo.Local);

    /// <summary>改前→改後逐欄位（新增只有「改後」、刪除只有「改前」）。</summary>
    private static List<AuditChange> Changes(AuditLog log)
    {
        var before = Parse(log.Before);
        var after = Parse(log.After);
        return before.Keys.Concat(after.Keys).Distinct()
            .Select(k => new AuditChange(k, before.GetValueOrDefault(k), after.GetValueOrDefault(k))).ToList();
    }

    private static Dictionary<string, string?> Parse(string? json)
    {
        var result = new Dictionary<string, string?>();
        if (string.IsNullOrWhiteSpace(json)) return result;
        using var doc = JsonDocument.Parse(json);
        foreach (var p in doc.RootElement.EnumerateObject())
            result[p.Name] = p.Value.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => p.Value.GetString(),
                _ => p.Value.ToString()
            };
        return result;
    }
}
