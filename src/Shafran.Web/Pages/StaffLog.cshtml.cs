using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// staff_log.php — Davomat jurnali. Фильтр POST {filtr_id (0 = все), filtr_fil (VSE / VSE_APT / ID), filtr_date1, filtr_date2} как в оригинале.
/// Отметка через сайт (вместо Telegram-бота): POST ?handler=mark {action 1|2, lat, lng, acc} → проверка геозоны филиала.
public class StaffLogModel(AppDb db, UserCtx u, Attendance att) : AppPage(db, u)
{
    public StaffFilter F { get; set; } = null!;
    public List<Staff> StaffList { get; set; } = new();
    public List<Branch> Branches { get; set; } = new();
    public List<StaffLog> Rows { get; set; } = new();
    public List<(DateOnly Day, List<StaffLog> Logs)> Days { get; set; } = new();
    public StaffLog? Last { get; set; }
    public double Radius => att.Radius;
    [TempData] public string? Msg { get; set; }
    [TempData] public bool MsgOk { get; set; }

    public async Task OnGetAsync()
    {
        F = StaffFilter.FromQuery(Request.Query, 0);   // по умолчанию — сегодня, как в оригинале
        // ссылка из timesheet.php: ?user_id1=ID — этот сотрудник с 1-го числа месяца по сегодня (как в оригинале)
        if (int.TryParse(Request.Query["user_id1"], out var uid1) && uid1 != 0)
            F = F with { Id = uid1, D1 = new DateOnly(Clock.Today.Year, Clock.Today.Month, 1), D2 = Clock.Today };
        F = F.Restrict(U);
        StaffList = await FilterLists.StaffAsync(Db, U);
        Branches = await FilterLists.BranchesAsync(Db);
        var from = F.D1.ToDateTime(TimeOnly.MinValue); var to = F.D2.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var q = Db.StaffLogs.AsNoTracking().Include(x => x.Staff).Include(x => x.Branch).Where(x => x.Time >= from && x.Time < to);
        if (F.Id is int id) q = q.Where(x => x.StaffId == id);
        if (F.Fil is int fil) q = q.Where(x => x.BranchId == fil || (x.BranchId == null && x.Staff!.BranchId == fil));
        else if (F.AptOnly) q = q.Where(x => x.BranchId != 0);
        Rows = await q.OrderByDescending(x => x.Time).ThenByDescending(x => x.Id).Take(5000).ToListAsync();
        // как в оригинале: отдельная таблица на каждый день (новые дни сверху), внутри дня — по времени
        Days = Rows.GroupBy(x => DateOnly.FromDateTime(x.Time)).OrderByDescending(g => g.Key)
            .Select(g => (g.Key, g.OrderBy(x => x.Time).ThenBy(x => x.Id).ToList())).ToList();
        Last = await att.LastTodayAsync(Me.Id);
    }

    public IActionResult OnPost() => Redirect("/staff_log.php?" + StaffFilter.ToQuery(Request.Form));

    public async Task<IActionResult> OnPostMarkAsync(int action, double? lat, double? lng, double? acc)
    {
        var r = await att.CheckAsync(Me, action, null, lat, lng, acc, HttpContext);
        Msg = r.Message + (r.Ok && r.Branch != null ? $" — {r.Branch} ({r.Distance:0} m)" : "");
        MsgOk = r.Ok;
        return Redirect("/staff_log.php");
    }
}
