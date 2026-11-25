using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// staff_log.php — Davomat jurnali. Фильтр POST {filtr_id, filtr_fil, filtr_date1, filtr_date2} (VSE / VSE_APT как в оригинале).
/// Отметка через сайт (вместо Telegram-бота): POST ?handler=mark {action 1|2, lat, lng, acc} → проверка геозоны филиала.
public class StaffLogModel(AppDb db, UserCtx u, Attendance att) : AppPage(db, u)
{
    public StaffFilter F { get; set; } = null!;
    public List<Staff> StaffList { get; set; } = new();
    public List<Branch> Branches { get; set; } = new();
    public List<StaffLog> Rows { get; set; } = new();
    public StaffLog? Last { get; set; }
    public double Radius => att.Radius;
    [TempData] public string? Msg { get; set; }
    [TempData] public bool MsgOk { get; set; }

    public async Task OnGetAsync()
    {
        F = StaffFilter.FromQuery(Request.Query, 0);
        if (!Request.Query.ContainsKey("filtr_date1")) F = F with { D1 = Clock.Today };
        F = F.Restrict(U);
        var sq = Db.Staff.AsNoTracking().Where(x => x.IsActive && x.Access != AccessLevel.Mijoz);
        if (U.Level == 4) { var br = Me.BranchId; sq = sq.Where(x => x.BranchId == br); }
        StaffList = await sq.OrderBy(x => x.FullName).ToListAsync();
        Branches = await Db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Id).ToListAsync();
        var from = F.D1.ToDateTime(TimeOnly.MinValue); var to = F.D2.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var q = Db.StaffLogs.AsNoTracking().Include(x => x.Staff).Include(x => x.Branch).Where(x => x.Time >= from && x.Time < to);
        if (F.Id is int id) q = q.Where(x => x.StaffId == id);
        if (F.Fil is int fil) q = q.Where(x => x.BranchId == fil || (x.BranchId == null && x.Staff!.BranchId == fil));
        else if (F.AptOnly) q = q.Where(x => x.BranchId != 0);
        Rows = await q.OrderByDescending(x => x.Time).Take(3000).ToListAsync();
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
