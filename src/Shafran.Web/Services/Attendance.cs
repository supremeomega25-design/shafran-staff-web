using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;

namespace Shafran.Web.Services;

/// Отметка прихода/ухода через сайт (вместо Telegram-бота оригинала).
/// Браузер присылает геолокацию; отметка принимается, если сотрудник в радиусе своего филиала (или любого филиала, если свой не задан).
/// Настройки (radius, точность GPS, интервал) — на странице settings.php, см. AppSettings.
/// Селфи и проверки телефона — см. SelfieRequiredAsync / CheckAsync (включается в settings.php).
public class Attendance(AppDb db, AppSettings settings, IConfiguration cfg, IWebHostEnvironment env, ILogger<Attendance> log)
{
    public record Result(bool Ok, string Message, string? Branch = null, double? Distance = null);

    // меняются админом на settings.php (по умолчанию — appsettings.json → Attendance)
    public double Radius => settings.Get("Attendance:RadiusM");
    double MaxAccuracy => settings.Get("Attendance:MaxAccuracyM");
    double MinGap => settings.Get("Attendance:MinGapMin");

    /// Расстояние между точками, м (гаверсинус)
    public static double Meters(double lat1, double lng1, double lat2, double lng2)
    {
        const double R = 6371000;
        double r(double d) => d * Math.PI / 180;
        var a = Math.Pow(Math.Sin(r(lat2 - lat1) / 2), 2) + Math.Cos(r(lat1)) * Math.Cos(r(lat2)) * Math.Pow(Math.Sin(r(lng2 - lng1) / 2), 2);
        return 2 * R * Math.Asin(Math.Sqrt(a));
    }

    /// Cookie с меткой устройства (браузера телефона)
    public const string DeviceCookie = "shafran.dev";
    const int MaxPhotoBytes = 1_500_000;

    /// 0 — выкл., 1 — каждый раз, 2 — случайно (в среднем 1 из N)
    public int SelfieMode => (int)settings.Get("Attendance:SelfieMode");

    /// Папка с селфи: uploads/selfie
    public string PhotoRoot
    {
        get
        {
            var d = cfg["Upload:Dir"] ?? "uploads";
            if (!Path.IsPathRooted(d)) d = Path.Combine(env.ContentRootPath, d);
            return Path.Combine(d, "selfie");
        }
    }

    /// Нужно ли селфи для этой отметки. В случайном режиме решение одно и то же для (сотрудник, день, действие),
    /// поэтому страница и сервер приходят к одному ответу; заранее его не угадать — в формуле секретная «соль».
    public async Task<bool> SelfieRequiredAsync(int staffId, int action)
    {
        var mode = SelfieMode;
        if (mode == 0) return false;
        if (mode == 1) return true;
        var n = Math.Max(2, (int)settings.Get("Attendance:SelfieEvery"));
        var salt = await db.Meta.AsNoTracking().Where(x => x.Key == "selfie_salt").Select(x => x.Value).FirstOrDefaultAsync();
        if (salt == null)
        {
            salt = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
            db.Meta.Add(new AppMeta { Key = "selfie_salt", Value = salt });
            try { await db.SaveChangesAsync(); } catch (DbUpdateException) { db.ChangeTracker.Clear(); salt = await db.Meta.AsNoTracking().Where(x => x.Key == "selfie_salt").Select(x => x.Value).FirstAsync(); }
        }
        var h = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{salt}:{staffId}:{Clock.Today:yyyy-MM-dd}:{action}"));
        return BitConverter.ToUInt32(h, 0) % (uint)n == 0;
    }

    /// Фото из формы: data:image/jpeg;base64,... → байты (только JPEG, не больше 1,5 МБ)
    public static byte[]? ParsePhoto(string? dataUrl)
    {
        if (string.IsNullOrWhiteSpace(dataUrl)) return null;
        var i = dataUrl.IndexOf("base64,", StringComparison.Ordinal);
        try
        {
            var bytes = Convert.FromBase64String(i >= 0 ? dataUrl[(i + 7)..] : dataUrl);
            return bytes.Length is > 1000 and <= MaxPhotoBytes && bytes[0] == 0xFF && bytes[1] == 0xD8 ? bytes : null;
        }
        catch (FormatException) { return null; }
    }

    /// Удаляет файлы селфи старше Attendance:PhotoDays (сама отметка остаётся)
    public async Task<int> CleanupPhotosAsync(CancellationToken ct = default)
    {
        var days = (int)settings.Get("Attendance:PhotoDays");
        var before = Clock.Now.AddDays(-days);
        var old = await db.StaffLogs.Where(x => x.PhotoPath != null && x.Time < before).ToListAsync(ct);
        foreach (var l in old)
        {
            try { var f = Path.Combine(PhotoRoot, l.PhotoPath!); if (File.Exists(f)) File.Delete(f); }
            catch (Exception ex) { log.LogWarning(ex, "Selfi: не удалось удалить {Path}", l.PhotoPath); }
            l.PhotoPath = null;
        }
        if (old.Count > 0) { await db.SaveChangesAsync(ct); log.LogInformation("Selfi: удалено {N} фото старше {Days} дней", old.Count, days); }
        return old.Count;
    }

    /// Последняя отметка сотрудника за сегодня (1 keldi / 2 ketdi) или null
    public async Task<StaffLog?> LastTodayAsync(int staffId)
    {
        var from = Clock.Today.ToDateTime(TimeOnly.MinValue);
        return await db.StaffLogs.AsNoTracking().Include(x => x.Branch)
            .Where(x => x.StaffId == staffId && x.Time >= from).OrderByDescending(x => x.Time).FirstOrDefaultAsync();
    }

    public async Task<Result> CheckAsync(Staff me, int action, int? branchId, double? lat, double? lng, double? accuracy, HttpContext http,
        byte[]? photo = null, string? deviceId = null)
    {
        if (action is not (1 or 2)) return new(false, "action?");
        if (photo == null && await SelfieRequiredAsync(me.Id, action))
            return new(false, "Selfi kerak: kameraga ruxsat bering va suratga oling.");
        string? photoHash = null;
        if (photo != null)
        {
            photoHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(photo));
            if (await db.StaffLogs.AnyAsync(x => x.PhotoHash == photoHash))
            {
                log.LogWarning("Davomat: {Staff} ({Id}) прислал уже использованное фото", me.FullName, me.Id);
                return new(false, "Bu surat avval yuborilgan. Yangi surat oling.");
            }
        }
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

        // подозрения — отметку не блокируют, а показываются в журнале и в отчёте «Shubhali belgilar»
        var flags = new List<string>();
        if (!string.IsNullOrEmpty(deviceId))
        {
            var since = Clock.Now.AddDays(-60);
            var myDevices = await db.StaffLogs.AsNoTracking().Where(x => x.StaffId == me.Id && x.DeviceId != null && x.Time >= since)
                .Select(x => x.DeviceId).Distinct().ToListAsync();
            if (myDevices.Count > 0 && !myDevices.Contains(deviceId)) flags.Add("yangi telefon");
            var today = Clock.Today.ToDateTime(TimeOnly.MinValue);
            var others = await db.StaffLogs.AsNoTracking().Where(x => x.DeviceId == deviceId && x.StaffId != me.Id && x.Time >= today)
                .Select(x => x.Staff!.FullName).Distinct().ToListAsync();
            if (others.Count > 0) flags.Add("bir telefondan: " + string.Join(", ", others));
        }
        if (near.d > allowed * 0.9) flags.Add($"radius chegarasida ({near.d:0}/{allowed:0} m)");
        if (accuracy is double acc && acc < 3) flags.Add($"GPS shubhali aniq ({acc:0.#} m)");

        var ua = http.Request.Headers.UserAgent.ToString();
        var row = new StaffLog
        {
            StaffId = me.Id, Action = action, BranchId = near.b.Id, Time = Clock.Now, Lat = lat, Lng = lng, Accuracy = accuracy,
            Distance = Math.Round(near.d, 1), Ip = InboxService.ClientIp(http), UserAgent = ua.Length > 300 ? ua[..300] : ua,
            DeviceId = deviceId, PhotoHash = photoHash, Flags = flags.Count > 0 ? string.Join("; ", flags)[..Math.Min(300, string.Join("; ", flags).Length)] : null
        };
        db.StaffLogs.Add(row);
        await db.SaveChangesAsync();
        if (photo != null)
        {
            var rel = Path.Combine(row.Time.ToString("yyyy-MM"), $"{row.Id}_{photoHash![..10].ToLowerInvariant()}.jpg");
            var full = Path.Combine(PhotoRoot, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await File.WriteAllBytesAsync(full, photo);
            row.PhotoPath = rel;
            await db.SaveChangesAsync();
        }
        if (flags.Count > 0) log.LogWarning("Davomat: подозрение {Staff} ({Id}): {Flags}", me.FullName, me.Id, row.Flags);
        log.LogInformation("Davomat: {Staff} ({Id}) {Act} «{Branch}», {Dist:0} м", me.FullName, me.Id, action == 1 ? "keldi" : "ketdi", near.b.Name, near.d);
        return new(true, action == 1 ? "Kelganingiz belgilandi" : "Ketganingiz belgilandi", near.b.Name, near.d);
    }
}
