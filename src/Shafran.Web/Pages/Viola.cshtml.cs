using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// viola.php — нарушения. POST {filtr_id, filtr_fil, filtr_date1, filtr_date2}; ?v_id= — по сотруднику
public class ViolaModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public StaffFilter F { get; set; } = null!;
    public List<Staff> StaffList { get; set; } = new();
    public List<Branch> Branches { get; set; } = new();
    public List<Violation> Rows { get; set; } = new();

    public async Task OnGetAsync(int? v_id)
    {
        // как в оригинале: viola.php запоминает последний фильтр (в сессии) — открываешь страницу снова, фильтр тот же.
        // Другие страницы фильтр не запоминают.
        var query = Request.Query;
        if (!query.Keys.Any(k => k.StartsWith("filtr_")) && Request.Cookies.TryGetValue(FilterCookie, out var saved) && !string.IsNullOrEmpty(saved))
            query = new Microsoft.AspNetCore.Http.QueryCollection(Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(saved));
        F = StaffFilter.FromQuery(query, 0);   // по умолчанию — сегодня, как в оригинале
        if (v_id is int vid) F = F with { Id = vid, D1 = query.ContainsKey("filtr_date1") ? F.D1 : new DateOnly(2000, 1, 1) };
        F = F.Restrict(U);
        StaffList = await FilterLists.StaffAsync(Db, U);
        Branches = await FilterLists.BranchesAsync(Db);
        var q = Db.Violations.AsNoTracking().Include(x => x.Violator).ThenInclude(x => x!.Branch).Include(x => x.Author)
            .Where(x => x.Date >= F.D1 && x.Date <= F.D2);
        if (F.Id is int id) q = q.Where(x => x.ViolatorId == id);
        if (F.Fil is int fil) q = q.Where(x => x.Violator!.BranchId == fil);
        else if (F.AptOnly) q = q.Where(x => x.Violator!.BranchId != 0);
        Rows = await q.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Take(2000).ToListAsync();
        var ids = Rows.SelectMany(x => new[] { x.HeadId, x.HeadOkById, x.CuratorId, x.AdminId }).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        Names = await Db.Staff.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.FullName);
    }

    const string FilterCookie = "viola_filtr";

    public IActionResult OnPost()
    {
        var q = StaffFilter.ToQuery(Request.Form);
        // cookie без срока = до закрытия браузера, как PHP-сессия
        Response.Cookies.Append(FilterCookie, q, new Microsoft.AspNetCore.Http.CookieOptions { HttpOnly = true, SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax, Path = "/viola.php" });
        return Redirect("/viola.php?" + q);
    }

    /// Подтверждение участника (галочка check.png): who = violator | head | curator | admin
    public async Task<IActionResult> OnPostOkAsync(int id, string who, string? back)
    {
        var v = await Db.Violations.FirstOrDefaultAsync(x => x.Id == id);
        if (v == null) return NotFound();
        var me = Me.Id; var now = Clock.Now;
        switch (who)
        {
            case "violator" when v.ViolatorId == me || U.IsAdmin: v.ViolatorOkAt ??= now; break;
            case "head" when v.HeadId == me || U.IsAdmin: v.HeadOkAt ??= now; v.HeadOkById ??= me; break;
            case "curator" when v.CuratorId == me || U.IsAdmin: v.CuratorOkAt ??= now; v.CuratorId ??= me; break;
            case "admin" when v.AdminId == me || U.IsAdmin: v.AdminOkAt ??= now; v.AdminId ??= me; break;
            default: return Denied();
        }
        await Db.SaveChangesAsync();
        return Redirect(back != null && back.StartsWith("/viola.php") ? back : "/viola.php");
    }

    /// Tushuntirish (нарушитель), Xulosa и Jarima (администрация)
    public async Task<IActionResult> OnPostTextAsync(int id, string? expl, string? concl, decimal? fine, string? back)
    {
        var v = await Db.Violations.FirstOrDefaultAsync(x => x.Id == id);
        if (v == null) return NotFound();
        if (expl != null && (v.ViolatorId == Me.Id || U.IsAdmin)) v.Explanation = expl.Trim();
        if (U.IsAdmin || v.AdminId == Me.Id)
        {
            if (concl != null) v.Conclusion = concl.Trim();
            if (fine != null) v.Fine = fine.Value;
        }
        await Db.SaveChangesAsync();
        return Redirect(back != null && back.StartsWith("/viola.php") ? back : "/viola.php");
    }

    public Dictionary<int, string> Names { get; set; } = new();
}
