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
        F = StaffFilter.FromQuery(Request.Query, 0);   // по умолчанию — сегодня, как в оригинале
        if (v_id is int vid) F = F with { Id = vid, D1 = Request.Query.ContainsKey("filtr_date1") ? F.D1 : new DateOnly(2000, 1, 1) };
        F = F.Restrict(U);
        StaffList = await FilterLists.StaffAsync(Db, U);
        Branches = await FilterLists.BranchesAsync(Db);
        var q = Db.Violations.AsNoTracking().Include(x => x.Violator).ThenInclude(x => x!.Branch).Include(x => x.Author)
            .Where(x => x.Date >= F.D1 && x.Date <= F.D2);
        if (F.Id is int id) q = q.Where(x => x.ViolatorId == id);
        if (F.Fil is int fil) q = q.Where(x => x.Violator!.BranchId == fil);
        else if (F.AptOnly) q = q.Where(x => x.Violator!.BranchId != 0);
        Rows = await q.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Take(2000).ToListAsync();
    }

    public IActionResult OnPost() => Redirect("/viola.php?" + StaffFilter.ToQuery(Request.Form));
}
