using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data;
using Schedule.Web.Data.Entities;
using Schedule.Web.Services;

namespace Schedule.Web.Areas.Admin.Controllers;

public class EmployeeInput
{
    [Required(ErrorMessage = "請輸入工號")] [StringLength(20)] [Display(Name = "工號")]
    public string EmpNo { get; set; } = "";
    [Required(ErrorMessage = "請輸入姓名")] [StringLength(50)] [Display(Name = "姓名")]
    public string Name { get; set; } = "";
    [Required] [Display(Name = "人員類別")]
    public string EmpType { get; set; } = Codes.EmpType.ATeam;
    [Display(Name = "在職")]
    public bool IsActive { get; set; } = true;
    [StringLength(200)] [Display(Name = "備註")]
    public string? Note { get; set; }

    // 新增時一併建立第一段班組期間
    [Display(Name = "班組")] public string? CrewCode { get; set; }
    [Display(Name = "班別時段")] public string? ShiftCode { get; set; }
    [Display(Name = "開始日")] public DateOnly? StartDate { get; set; }
}

public class CrewChangeInput
{
    public string EmpNo { get; set; } = "";
    [Required(ErrorMessage = "請選班組")] [Display(Name = "新班組")]
    public string CrewCode { get; set; } = "";
    [Required(ErrorMessage = "請選班別時段")] [Display(Name = "新班別時段")]
    public string ShiftCode { get; set; } = "";
    [Required(ErrorMessage = "請輸入生效日")] [Display(Name = "生效日")]
    public DateOnly? EffectiveDate { get; set; }
    [StringLength(200)] [Display(Name = "異動原因")]
    public string? Note { get; set; }
}

[Area("Admin"), Authorize(Policy = Roles.AdminPolicy)]
public class EmployeesController(AppDbContext db, ScheduleGenerator generator, TimeProvider clock) : Controller
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public async Task<IActionResult> Index(bool showInactive = false)
    {
        var q = db.Employees.Include(e => e.CrewPeriods).AsQueryable();
        if (!showInactive) q = q.Where(e => e.IsActive);
        var list = await q.OrderBy(e => e.EmpNo).ToListAsync();
        ViewBag.ShowInactive = showInactive;
        ViewBag.Today = Today;
        return View(list);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await FillOptions();
        return View(new EmployeeInput { StartDate = Today });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(EmployeeInput input)
    {
        input.EmpNo = input.EmpNo.Trim();
        if (await db.Employees.AnyAsync(e => e.EmpNo == input.EmpNo))
            ModelState.AddModelError(nameof(input.EmpNo), "這個工號已經存在");
        if (input.CrewCode is null) ModelState.AddModelError(nameof(input.CrewCode), "請選班組");
        if (input.ShiftCode is null) ModelState.AddModelError(nameof(input.ShiftCode), "請選班別時段");
        if (input.StartDate is null) ModelState.AddModelError(nameof(input.StartDate), "請輸入開始日");
        if (!ModelState.IsValid) { await FillOptions(); return View(input); }

        var now = DateTime.UtcNow;
        db.Employees.Add(new Employee
        {
            EmpNo = input.EmpNo, Name = input.Name.Trim(), EmpType = input.EmpType,
            IsActive = true, Note = input.Note, CreatedAt = now, UpdatedAt = now
        });
        db.EmployeeCrews.Add(new EmployeeCrew
        {
            EmpNo = input.EmpNo, StartDate = input.StartDate!.Value, CrewCode = input.CrewCode!,
            ShiftCode = input.ShiftCode!, Note = "建檔", CreatedAt = now
        });
        await db.SaveChangesAsync();

        var regenerated = await RegenerateIfScheduled(input.EmpNo, input.StartDate!.Value);
        TempData["Message"] = $"已新增 {input.Name}" + regenerated;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var e = await db.Employees.Include(x => x.CrewPeriods).FirstOrDefaultAsync(x => x.EmpNo == id);
        if (e is null) return NotFound();
        await FillOptions();
        ViewBag.Periods = e.CrewPeriods.OrderByDescending(p => p.StartDate).ToList();
        ViewBag.CrewChange = new CrewChangeInput
        {
            EmpNo = id, EffectiveDate = Today,
            CrewCode = CurrentPeriod(e)?.CrewCode ?? "", ShiftCode = CurrentPeriod(e)?.ShiftCode ?? ""
        };
        return View(new EmployeeInput { EmpNo = e.EmpNo, Name = e.Name, EmpType = e.EmpType, IsActive = e.IsActive, Note = e.Note });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, EmployeeInput input)
    {
        var e = await db.Employees.FindAsync(id);
        if (e is null) return NotFound();
        ModelState.Remove(nameof(input.EmpNo));
        if (!ModelState.IsValid) return await Edit(id);

        e.Name = input.Name.Trim();
        e.EmpType = input.EmpType;
        e.IsActive = input.IsActive;
        e.Note = input.Note;
        e.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["Message"] = $"已儲存 {e.Name}";
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>調班組／換班別：結束目前期間，從生效日起建立新期間，並重算之後的班表。</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeCrew(CrewChangeInput input)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join("、", ModelState.Values.SelectMany(v => v.Errors).Select(x => x.ErrorMessage));
            return RedirectToAction(nameof(Edit), new { id = input.EmpNo });
        }

        var eff = input.EffectiveDate!.Value;
        var periods = await db.EmployeeCrews.Where(p => p.EmpNo == input.EmpNo).ToListAsync();
        if (periods.Any(p => p.StartDate > eff))
        {
            TempData["Error"] = "生效日之後已經有其他期間，請先確認期間歷史";
            return RedirectToAction(nameof(Edit), new { id = input.EmpNo });
        }

        var current = periods.FirstOrDefault(p => p.Covers(eff));
        if (current is not null && current.StartDate == eff)
        {
            // 同一天開始：直接改這一段
            current.CrewCode = input.CrewCode;
            current.ShiftCode = input.ShiftCode;
            current.Note = input.Note;
        }
        else
        {
            if (current is not null) current.EndDate = eff.AddDays(-1);
            db.EmployeeCrews.Add(new EmployeeCrew
            {
                EmpNo = input.EmpNo, StartDate = eff, CrewCode = input.CrewCode, ShiftCode = input.ShiftCode,
                Note = input.Note, CreatedAt = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();

        var regenerated = await RegenerateIfScheduled(input.EmpNo, eff);
        TempData["Message"] = $"{eff:yyyy'/'MM'/'dd} 起改為 {input.CrewCode} 班／{input.ShiftCode}" + regenerated;
        return RedirectToAction(nameof(Edit), new { id = input.EmpNo });
    }

    /// <summary>
    /// 修改一段歷史期間（改錯時用）：開始日、班組、班別時段、備註。start 是原本的開始日。
    /// 改開始日時上一段的結束日跟著移，前後保持接在一起；不能跨過上一段或下一段的開始日。
    /// 改完從受影響的第一天起重算這個人已產生的班表，今天以前也算（手動改過的不動）。
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePeriod(string id, DateOnly start, DateOnly? newStart, string? crewCode, string? shiftCode, string? note)
    {
        var periods = await db.EmployeeCrews.Where(p => p.EmpNo == id).ToListAsync();
        var target = periods.FirstOrDefault(p => p.StartDate == start);
        if (target is null) return NotFound();

        string? error = newStart is null ? "請輸入開始日"
            : !await db.Crews.AnyAsync(c => c.Code == crewCode) ? "請選班組"
            : !await db.ShiftTypes.AnyAsync(s => s.Code == shiftCode) ? "請選班別時段"
            : note?.Length > 200 ? "備註最多 200 個字"
            : CrewPeriodChain.CheckNewStart(periods, target, newStart.Value);
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Edit), new { id });
        }

        var ns = newStart!.Value;
        await using var tx = await db.Database.BeginTransactionAsync();
        if (ns == start)
        {
            target.CrewCode = crewCode!;
            target.ShiftCode = shiftCode!;
            target.Note = note;
        }
        else
        {
            // 開始日是主鍵的一部分：刪掉舊的再新增
            CrewPeriodChain.MoveStart(periods, target, ns);
            db.EmployeeCrews.Remove(target);
            await db.SaveChangesAsync();
            db.EmployeeCrews.Add(new EmployeeCrew
            {
                EmpNo = id, StartDate = ns, EndDate = target.EndDate, CrewCode = crewCode!, ShiftCode = shiftCode!,
                Note = note, CreatedAt = target.CreatedAt
            });
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        var from = ns < start ? ns : start;
        var regenerated = await RegenerateIfScheduled(id, from, includePast: true);
        TempData["Message"] = $"已修改 {D(ns)} 起的期間：{crewCode} 班／{shiftCode}" + regenerated;
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>
    /// 刪除一段歷史期間（調班調錯時用）：上一段原本接在它前面的話，延長到它的結束日（等於復原這次調班）。
    /// 至少要留一段。刪完從這段的開始日起重算這個人已產生的班表，今天以前也算（手動改過的不動）。
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeletePeriod(string id, DateOnly start)
    {
        var periods = await db.EmployeeCrews.Where(p => p.EmpNo == id).ToListAsync();
        var target = periods.FirstOrDefault(p => p.StartDate == start);
        if (target is null) return NotFound();
        if (periods.Count == 1)
        {
            TempData["Error"] = "至少要留一段班組期間；要改內容請按「修改」";
            return RedirectToAction(nameof(Edit), new { id });
        }

        var prev = CrewPeriodChain.ExtendPreviousOver(periods, target);
        db.EmployeeCrews.Remove(target);
        await db.SaveChangesAsync();

        var regenerated = await RegenerateIfScheduled(id, start, includePast: true);
        TempData["Message"] = $"已刪除 {D(start)} 起的期間"
            + (prev is not null ? $"，{D(prev.StartDate)} 起的 {prev.CrewCode} 班延長到{(prev.EndDate is { } e ? " " + D(e) : "現在")}" : "")
            + regenerated;
        return RedirectToAction(nameof(Edit), new { id });
    }

    private static string D(DateOnly d) => d.ToString("yyyy'/'MM'/'dd");

    /// <summary>已經產生過班表的日子，從 from 起替這個人重算（手動改過的不動）。includePast：改錯歷史時今天以前也重算。</summary>
    private async Task<string> RegenerateIfScheduled(string empNo, DateOnly from, bool includePast = false)
    {
        var lastDate = await db.Attendances.MaxAsync(a => (DateOnly?)a.WorkDate);
        if (lastDate is null || lastDate < from) return "";
        // 只重算已經產生過的範圍，不替很久以前沒產生過的日子補班表
        var firstDate = await db.Attendances.MinAsync(a => a.WorkDate);
        if (from < firstDate) from = firstDate;
        var s = await generator.GenerateAsync(from, lastDate.Value, empNo, includePast);
        return $"；已重算班表（新增 {s.Inserted}、更新 {s.Updated}、刪除 {s.Deleted} 天）";
    }

    private EmployeeCrew? CurrentPeriod(Employee e)
        => e.CrewPeriods.FirstOrDefault(p => p.Covers(Today)) ?? e.CrewPeriods.MaxBy(p => p.StartDate);

    private async Task FillOptions()
    {
        ViewBag.Crews = new SelectList(await db.Crews.Where(c => c.IsActive).OrderBy(c => c.Code).ToListAsync(), "Code", "Name");
        ViewBag.Shifts = new SelectList(await db.ShiftTypes.Where(s => s.IsActive).OrderBy(s => s.Code)
            .Select(s => new { s.Code, Label = s.Code + " " + s.Name }).ToListAsync(), "Code", "Label");
        ViewBag.EmpTypes = new SelectList(Codes.EmpType.All);
    }
}
