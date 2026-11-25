using Microsoft.AspNetCore.Http;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// Общий фильтр {filtr_id, filtr_fil, filtr_date1, filtr_date2} — передаётся через query после POST.
/// Как в оригинале: filtr_id = "VSE" (все) или ID сотрудника; filtr_fil = "VSE" (все), "VSE_APT" (все аптеки, без офиса) или ID филиала.
/// ID 0 — реальные значения (Офис, admin), поэтому «все» = null.
public record StaffFilter(int? Id, int? Fil, bool AptOnly, DateOnly D1, DateOnly D2)
{
    public const string All = "VSE", AllApt = "VSE_APT";

    public static StaffFilter FromQuery(IQueryCollection q, int defaultDays = 0)
    {
        var t = Clock.Today;
        int? id = int.TryParse(q["filtr_id"], out var i) ? i : null;
        var fs = q["filtr_fil"].ToString();
        int? fil = int.TryParse(fs, out var f) ? f : null;
        var d1 = DateOnly.TryParse(q["filtr_date1"], out var a) ? a : (defaultDays > 0 ? t.AddDays(-defaultDays) : new DateOnly(t.Year, t.Month, 1));
        var d2 = DateOnly.TryParse(q["filtr_date2"], out var b) ? b : t;
        return new StaffFilter(id, fil, fs == AllApt, d1, d2);
    }

    public string IdValue => Id?.ToString() ?? All;
    public string FilValue => Fil?.ToString() ?? (AptOnly ? AllApt : All);

    /// Видимость как в оригинале: уровень ≤ 3 — все; 4 (заведующий) — только свой филиал; 5–6 — только сам
    public StaffFilter Restrict(UserCtx u)
    {
        if (u.Me == null) return this;
        if (u.Level >= 5) return this with { Id = u.Me.Id, Fil = null, AptOnly = false };
        if (u.Level == 4) return this with { Fil = u.Me.BranchId ?? -1, AptOnly = false };
        return this;
    }

    public static string ToQuery(IFormCollection f) =>
        $"filtr_id={Uri.EscapeDataString(f["filtr_id"].ToString())}&filtr_fil={Uri.EscapeDataString(f["filtr_fil"].ToString())}" +
        $"&filtr_date1={Uri.EscapeDataString(f["filtr_date1"].ToString())}&filtr_date2={Uri.EscapeDataString(f["filtr_date2"].ToString())}";
}
