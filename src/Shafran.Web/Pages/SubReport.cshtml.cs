using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// subreport.php — Podotchet, как в оригинале:
///  • сверху — остатки по организациям за всё время (Berish − Qaytarish), только ненулевые, и «Общая сумма» (= «Подотчет» в fin.php);
///  • фильтр {filtr_date1, filtr_date2} (по умолчанию — сегодня) и список операций ?sort=id|date|type|org_id|author_id.
/// Тип 1 Berish показывается как «Расход» (красным), 2 Qaytarish — «Приход».
public class SubReportModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public DateOnly D1 { get; set; }
    public DateOnly D2 { get; set; }
    public string? Sort { get; set; }
    public record Line(int OrgId, string Org, decimal Rest);
    public List<Line> Rows { get; set; } = new();
    public List<SubReport> Items { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(DateOnly? filtr_date1, DateOnly? filtr_date2, string? sort)
    {
        if (!U.IsManager) return Denied();
        var t = Clock.Today;
        D1 = filtr_date1 ?? t; D2 = filtr_date2 ?? t; Sort = sort;
        var g = await Db.SubReports.AsNoTracking().GroupBy(x => x.OrgId)
            .Select(g => new { g.Key, Rest = g.Sum(x => x.Type == 1 ? x.Amount : -x.Amount) }).ToListAsync();
        g = g.Where(x => x.Rest != 0).ToList();
        var ids = g.Select(x => x.Key).ToList();
        var names = await Db.FinOrgs.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name);
        Rows = g.OrderBy(x => x.Key).Select(x => new Line(x.Key, names.GetValueOrDefault(x.Key, "#" + x.Key), x.Rest)).ToList();

        var q = Db.SubReports.AsNoTracking().Include(x => x.Org).Include(x => x.Author).Where(x => x.Date >= D1 && x.Date <= D2);
        q = sort switch
        {
            "date" => q.OrderBy(x => x.Date).ThenBy(x => x.Id),
            "type" => q.OrderBy(x => x.Type).ThenByDescending(x => x.Id),
            "org_id" => q.OrderBy(x => x.OrgId).ThenByDescending(x => x.Id),
            "author_id" or "author" => q.OrderBy(x => x.AuthorId).ThenByDescending(x => x.Id),
            _ => q.OrderByDescending(x => x.Id)
        };
        Items = await q.Take(1000).ToListAsync();
        return Page();
    }

    public IActionResult OnPost(DateOnly? filtr_date1, DateOnly? filtr_date2) =>
        Redirect($"/subreport.php?sort=id&filtr_date1={filtr_date1:yyyy-MM-dd}&filtr_date2={filtr_date2:yyyy-MM-dd}");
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
        return Redirect("/subreport.php");
    }
}
