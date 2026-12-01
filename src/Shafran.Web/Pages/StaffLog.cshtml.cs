using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// staff_log.php — Davomat jurnali. Фильтр POST {filtr_id (0 = все), filtr_fil (VSE / VSE_APT / ID), filtr_date1, filtr_date2} как в оригинале.
/// Отметка через сайт (вместо Telegram-бота): POST ?handler=mark {action 1|2, lat, lng, acc} → проверка геозоны филиала.
public class StaffLogModel(AppDb db, UserCtx u, Attendance att, AppSettings settings) : AppPage(db, u)
{
    public StaffFilter F { get; set; } = null!;
    public List<Staff> StaffList { get; set; } = new();
    public List<Branch> Branches { get; set; } = new();
    public List<StaffLog> Rows { get; set; } = new();
    public List<(DateOnly Day, List<StaffLog> Logs)> Days { get; set; } = new();
    public StaffLog? Last { get; set; }
    public double Radius => att.Radius;
    /// Нужно ли селфи для «Keldim» / «Ketdim» сегодня (решает сервер; в случайном режиме — заранее не угадать)
    public bool Selfie1 { get; set; }
    public bool Selfie2 { get; set; }
    /// ?shubhali=1 — только отметки с подозрениями
    public bool OnlySuspicious { get; set; }
    [TempData] public string? Msg { get; set; }
    [TempData] public bool MsgOk { get; set; }

    public async Task OnGetAsync()
    {
        F = StaffFilter.FromQuery(Request.Query, 0);   // по умолчанию — сегодня, как в оригинале
        // ссылка из timesheet.php: ?user_id1=ID — этот сотрудник с 1-го числа месяца по сегодня (как в оригинале)
        if (int.TryParse(Request.Query["user_id1"], out var uid1) && uid1 != 0)
            F = F with { Id = uid1, D1 = new DateOnly(Clock.Today.Year, Clock.Today.Month, 1), D2 = Clock.Today };
        F = F.Restrict(U);
        OnlySuspicious = Request.Query["shubhali"] == "1" && U.Level <= 4;
        EnsureDeviceCookie();
        Selfie1 = await att.SelfieRequiredAsync(Me.Id, 1);
        Selfie2 = await att.SelfieRequiredAsync(Me.Id, 2);
        StaffList = await FilterLists.StaffAsync(Db, U);
        Branches = await FilterLists.BranchesAsync(Db);
        var from = F.D1.ToDateTime(TimeOnly.MinValue); var to = F.D2.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var q = Db.StaffLogs.AsNoTracking().Include(x => x.Staff).Include(x => x.Branch).Where(x => x.Time >= from && x.Time < to);
        if (F.Id is int id) q = q.Where(x => x.StaffId == id);
        if (F.Fil is int fil) q = q.Where(x => x.BranchId == fil || (x.BranchId == null && x.Staff!.BranchId == fil));
        else if (F.AptOnly) q = q.Where(x => x.BranchId != 0);
        if (OnlySuspicious) q = q.Where(x => x.Flags != null);
        Rows = await q.OrderByDescending(x => x.Time).ThenByDescending(x => x.Id).Take(5000).ToListAsync();
        // как в оригинале: отдельная таблица на каждый день (новые дни сверху), внутри дня — по времени
        Days = Rows.GroupBy(x => DateOnly.FromDateTime(x.Time)).OrderByDescending(g => g.Key)
            .Select(g => (g.Key, g.OrderBy(x => x.Time).ThenBy(x => x.Id).ToList())).ToList();
        Last = await att.LastTodayAsync(Me.Id);
    }

    public IActionResult OnPost() => Redirect("/staff_log.php?" + StaffFilter.ToQuery(Request.Form));

    public async Task<IActionResult> OnPostMarkAsync(int action, double? lat, double? lng, double? acc, string? photo)
    {
        var bytes = Attendance.ParsePhoto(photo);
        if (!string.IsNullOrEmpty(photo) && bytes == null) { Msg = "Surat noto'g'ri formatda. Qayta urinib ko'ring."; MsgOk = false; return Redirect("/staff_log.php"); }
        var r = await att.CheckAsync(Me, action, null, lat, lng, acc, HttpContext, bytes, Request.Cookies[Attendance.DeviceCookie]);
        Msg = r.Message + (r.Ok && r.Branch != null ? $" — {r.Branch} ({r.Distance:0} m)" : "");
        MsgOk = r.Ok;
        return Redirect("/staff_log.php");
    }

    /// Метка устройства: случайная, хранится в cookie браузера 2 года
    void EnsureDeviceCookie()
    {
        if (!string.IsNullOrEmpty(Request.Cookies[Attendance.DeviceCookie])) return;
        Response.Cookies.Append(Attendance.DeviceCookie, Guid.NewGuid().ToString("N"), new CookieOptions
        {
            Expires = DateTimeOffset.UtcNow.AddYears(2), HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps, IsEssential = true
        });
    }

    /// Можно ли смотреть селфи этой отметки: своё — всегда; офис (1–3) — все; мудир (4) — своей аптеки, если разрешено в настройках
    public bool CanSeePhoto(StaffLog l) =>
        l.StaffId == Me.Id || U.IsManager
        || (U.Level == 4 && settings.Get("Attendance:PhotoViewers") >= 1 && Me.BranchId != null && (l.BranchId == Me.BranchId || l.Staff?.BranchId == Me.BranchId));

    /// staff_log.php?handler=photo&id= — файл селфи с проверкой прав
    public async Task<IActionResult> OnGetPhotoAsync(long id)
    {
        var l = await Db.StaffLogs.AsNoTracking().Include(x => x.Staff).FirstOrDefaultAsync(x => x.Id == id);
        if (l?.PhotoPath == null) return NotFound();
        if (!CanSeePhoto(l)) return Denied();
        var full = Path.GetFullPath(Path.Combine(att.PhotoRoot, l.PhotoPath));
        if (!full.StartsWith(Path.GetFullPath(att.PhotoRoot)) || !System.IO.File.Exists(full)) return NotFound();
        Response.Headers.CacheControl = "private, max-age=86400";
        return PhysicalFile(full, "image/jpeg");
    }
}
