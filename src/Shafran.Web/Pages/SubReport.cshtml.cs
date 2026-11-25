using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// subreport.php — Podotchet: остаток подотчётных денег по организациям (Berish − Qaytarish) за период. POST {filtr_date1, filtr_date2}
public class SubReportModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public DateOnly D1 { get; set; }
    public DateOnly D2 { get; set; }
    public record Line(int OrgId, string Org, decimal Given, decimal Returned) { public decimal Rest => Given - Returned; }
    public List<Line> Rows { get; set; } = new();
    public List<SubReport> Items { get; set; } = new();
    public int? Org { get; set; }

    public async Task<IActionResult> OnGetAsync(DateOnly? filtr_date1, DateOnly? filtr_date2, int? org)
    {
        if (!U.IsManager) return Denied();
        var t = Clock.Today;
        D1 = filtr_date1 ?? new DateOnly(t.Year, 1, 1); D2 = filtr_date2 ?? t; Org = org;
        var q = Db.SubReports.AsNoTracking().Where(x => x.Date >= D1 && x.Date <= D2);
        var g = await q.GroupBy(x => x.OrgId).Select(g => new
        {
            g.Key,
            Given = g.Where(x => x.Type == 1).Sum(x => x.Amount),
            Ret = g.Where(x => x.Type == 2).Sum(x => x.Amount)
        }).ToListAsync();
        var ids = g.Select(x => x.Key).ToList();
        var names = await Db.FinOrgs.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name);
        Rows = g.Select(x => new Line(x.Key, names.GetValueOrDefault(x.Key, "#" + x.Key), x.Given, x.Ret)).OrderBy(x => x.Org).ToList();
        if (org is int o)
            Items = await q.Where(x => x.OrgId == o).Include(x => x.Author).OrderBy(x => x.Date).ThenBy(x => x.Id).ToListAsync();
        return Page();
    }

    public IActionResult OnPost(DateOnly? filtr_date1, DateOnly? filtr_date2) =>
        Redirect($"/subreport.php?filtr_date1={filtr_date1:yyyy-MM-dd}&filtr_date2={filtr_date2:yyyy-MM-dd}");
}

/// subreport_new.php — POST {date, type (1 Berish / 2 Qaytarish), organ_id, summa, comment}
public class SubReportNewModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<FinOrg> Orgs { get; set; } = new();
    public List<SubReport> Last { get; set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        if (!U.IsManager) return Denied();
        Orgs = await Db.FinOrgs.AsNoTracking().Where(x => !x.IsDeleted).OrderBy(x => x.Name).ToListAsync();
        Last = await Db.SubReports.AsNoTracking().Include(x => x.Org).Include(x => x.Author).OrderByDescending(x => x.Id).Take(30).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(DateOnly? date, int type, int organ_id, decimal summa, string? comment)
    {
        if (!U.IsManager) return Denied();
        if (organ_id == 0 || summa <= 0 || type is not (1 or 2)) return Redirect("/subreport_new.php");
        Db.SubReports.Add(new SubReport
        {
            Date = date ?? Clock.Today, Type = type, OrgId = organ_id, Amount = summa,
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(), AuthorId = Me.Id, CreatedAt = Clock.Now
        });
        await Db.SaveChangesAsync();
        return Redirect("/subreport_new.php");
    }
}
