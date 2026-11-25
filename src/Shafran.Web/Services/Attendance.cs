using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;

namespace Shafran.Web.Services;

/// Отметка прихода/ухода через сайт (вместо Telegram-бота оригинала).
/// Браузер присылает геолокацию; отметка принимается, если сотрудник в радиусе своего филиала (или любого филиала, если свой не задан).
/// Настройки: Attendance:RadiusM (по умолчанию 150), Attendance:MaxAccuracyM (200), Attendance:MinGapMin (2).
public class Attendance(AppDb db, IConfiguration cfg, ILogger<Attendance> log)
{
    public record Result(bool Ok, string Message, string? Branch = null, double? Distance = null);

    public double Radius => cfg.GetValue("Attendance:RadiusM", 150.0);
    double MaxAccuracy => cfg.GetValue("Attendance:MaxAccuracyM", 200.0);
    int MinGap => cfg.GetValue("Attendance:MinGapMin", 2);

    /// Расстояние между точками, м (гаверсинус)
    public static double Meters(double lat1, double lng1, double lat2, double lng2)
    {
        const double R = 6371000;
        double r(double d) => d * Math.PI / 180;
        var a = Math.Pow(Math.Sin(r(lat2 - lat1) / 2), 2) + Math.Cos(r(lat1)) * Math.Cos(r(lat2)) * Math.Pow(Math.Sin(r(lng2 - lng1) / 2), 2);
        return 2 * R * Math.Asin(Math.Sqrt(a));
    }

    /// Последняя отметка сотрудника за сегодня (1 keldi / 2 ketdi) или null
    public async Task<StaffLog?> LastTodayAsync(int staffId)
    {
        var from = Clock.Today.ToDateTime(TimeOnly.MinValue);
        return await db.StaffLogs.AsNoTracking().Include(x => x.Branch)
            .Where(x => x.StaffId == staffId && x.Time >= from).OrderByDescending(x => x.Time).FirstOrDefaultAsync();
    }

    public async Task<Result> CheckAsync(Staff me, int action, int? branchId, double? lat, double? lng, double? accuracy, HttpContext http)
    {
        if (action is not (1 or 2)) return new(false, "action?");
        if (lat == null || lng == null) return new(false, "Joylashuv aniqlanmadi. Brauzerda geolokatsiyaga ruxsat bering.");
        if (accuracy > MaxAccuracy) return new(false, $"Joylashuv aniqligi past ({accuracy:0} m). Ochiq joyga chiqib qayta urinib ko'ring.");

        var last = await db.StaffLogs.AsNoTracking().Where(x => x.StaffId == me.Id).OrderByDescending(x => x.Time).FirstOrDefaultAsync();
        if (last != null && last.Action == action && (Clock.Now - last.Time).TotalMinutes < MinGap)
            return new(false, "Bu belgi hozirgina qo'yilgan.");

        var branches = await db.Branches.AsNoTracking().Where(x => x.IsActive && x.Lat != null && x.Lng != null).ToListAsync();
        // кандидаты: явно выбранный филиал → свой филиал → любой
        var target = branchId ?? me.BranchId;
        var cands = target != null ? branches.Where(b => b.Id == target).ToList() : new List<Branch>();
        if (cands.Count == 0) cands = branches;
        var near = cands.Select(b => (b, d: Meters(lat.Value, lng.Value, b.Lat!.Value, b.Lng!.Value))).OrderBy(x => x.d).FirstOrDefault();
        if (near.b == null) return new(false, "Filial koordinatalari kiritilmagan.");
        // допускаем погрешность GPS: радиус + точность (но не больше 2× радиуса)
        var allowed = Radius + Math.Min(accuracy ?? 0, Radius);
        if (near.d > allowed)
        {
            log.LogInformation("Davomat: отказ {Staff} ({Id}) — {Dist:0} м до «{Branch}» (допуск {Allowed:0} м)", me.FullName, me.Id, near.d, near.b.Name, allowed);
            return new(false, $"Siz filialdan uzoqdasiz: «{near.b.Name}» gacha {near.d:0} m (ruxsat {allowed:0} m).", near.b.Name, near.d);
        }

        var ua = http.Request.Headers.UserAgent.ToString();
        db.StaffLogs.Add(new StaffLog
        {
            StaffId = me.Id, Action = action, BranchId = near.b.Id, Time = Clock.Now, Lat = lat, Lng = lng, Accuracy = accuracy,
            Distance = Math.Round(near.d, 1), Ip = InboxService.ClientIp(http), UserAgent = ua.Length > 300 ? ua[..300] : ua
        });
        await db.SaveChangesAsync();
        log.LogInformation("Davomat: {Staff} ({Id}) {Act} «{Branch}», {Dist:0} м", me.FullName, me.Id, action == 1 ? "keldi" : "ketdi", near.b.Name, near.d);
        return new(true, action == 1 ? "Kelganingiz belgilandi" : "Ketganingiz belgilandi", near.b.Name, near.d);
    }
}
