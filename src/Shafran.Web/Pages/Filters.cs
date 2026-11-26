using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// Общий фильтр {filtr_id, filtr_fil, filtr_date1, filtr_date2} — как в оригинале.
/// Оригинал НЕ запоминает фильтр: он действует только в ответе на «Filtrlash» (POST). У нас POST → GET с теми же полями в query,
/// поэтому обычный переход по меню (без query) всегда показывает значения по умолчанию — как в оригинале.
/// filtr_id: "0" (Xamma xodimlar) или ID сотрудника. Старое "VSE" тоже понимаем.
/// filtr_fil: "VSE" (Xamma filiallar), "VSE_APT" (Xamma dorixonalar — без офиса) или ID филиала (0 = Офис — реальный филиал).
public record StaffFilter(int? Id, int? Fil, bool AptOnly, DateOnly D1, DateOnly D2)
{
    public const string AllStaff = "0", All = "VSE", AllApt = "VSE_APT";

    /// ID сотрудника из filtr_id; "0", "VSE", пусто — все (ID 0 = Administrator, его в списке нет, как в оригинале)
    public static int? ParseStaff(string? s) => int.TryParse(s, out var i) && i != 0 ? i : null;

    public static StaffFilter FromQuery(IQueryCollection q, int defaultDays = -1)
    {
        var t = Clock.Today;
        var fs = q["filtr_fil"].ToString();
        int? fil = int.TryParse(fs, out var f) ? f : null;
        // defaultDays: -1 — с 1-го числа месяца, 0 — только сегодня (как в оригинале для журналов), N — последние N дней
        var def = defaultDays < 0 ? new DateOnly(t.Year, t.Month, 1) : t.AddDays(-defaultDays);
        var d1 = DateOnly.TryParse(q["filtr_date1"], out var a) ? a : def;
        var d2 = DateOnly.TryParse(q["filtr_date2"], out var b) ? b : t;
        return new StaffFilter(ParseStaff(q["filtr_id"]), fil, fs == AllApt, d1, d2);
    }

    public string IdValue => Id?.ToString() ?? AllStaff;
    public string FilValue => Fil?.ToString() ?? (AptOnly ? AllApt : All);

    /// Видимость как в оригинале: уровень ≤ 3 — все; 4 (заведующий) — только свой филиал; 5–6 — только сам
    public StaffFilter Restrict(UserCtx u)
    {
        if (u.Me == null) return this;
        if (u.Level >= 5) return this with { Id = u.Me.Id, Fil = null, AptOnly = false };
        if (u.Level == 4) return this with { Fil = u.Me.BranchId ?? -1, AptOnly = false };
        return this;
    }

    public static string ToQuery(IFormCollection f)
    {
        var parts = new List<string>();
        foreach (var k in new[] { "filtr_id", "filtr_fil", "filtr_date1", "filtr_date2", "month" })
            if (f.ContainsKey(k)) parts.Add(k + "=" + Uri.EscapeDataString(f[k].ToString()));
        return string.Join("&", parts);
    }
}

/// Списки для селектов фильтра — как в оригинале:
/// сотрудники — активные, без клиентов (Mijoz) и без Administrator, по алфавиту (латиница, затем кириллица);
/// филиалы — активные, без «КЛИЕНТ», по алфавиту («Офис» на кириллице оказывается в конце, как в оригинале).
public static class FilterLists
{
    public const string ClientBranchName = "КЛИЕНТ";

    public static async Task<List<Staff>> StaffAsync(AppDb db, UserCtx u)
    {
        var q = db.Staff.AsNoTracking().Where(x => x.IsActive && x.Id != 0 && x.Access != AccessLevel.Mijoz);
        if (u.Level == 4 && u.Me != null) { var br = u.Me.BranchId; q = q.Where(x => x.BranchId == br); }
        var list = await q.ToListAsync();
        // сортировка в памяти: collation PostgreSQL на macOS сортирует кириллицу неправильно
        return list.OrderBy(x => (x.FullName ?? "").Trim(), StringComparer.Ordinal).ToList();
    }

    public static async Task<List<Branch>> BranchesAsync(AppDb db)
    {
        var list = await db.Branches.AsNoTracking().Where(x => x.IsActive && x.Name != ClientBranchName).ToListAsync();
        return list.OrderBy(x => (x.Name ?? "").Trim(), StringComparer.Ordinal).ToList();
    }
}
