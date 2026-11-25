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
        F = StaffFilter.FromQuery(Request.Query, 90);
        if (v_id is int vid) F = F with { Id = vid, D1 = Request.Query.ContainsKey("filtr_date1") ? F.D1 : new DateOnly(2000, 1, 1) };
        F = F.Restrict(U);
        var sq = Db.Staff.AsNoTracking().Where(x => x.IsActive && x.Access != AccessLevel.Mijoz);
        if (U.Level == 4) { var br = Me.BranchId; sq = sq.Where(x => x.BranchId == br); }
        StaffList = await sq.OrderBy(x => x.FullName).ToListAsync();
        Branches = await Db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).ToListAsync();
        var q = Db.Violations.AsNoTracking().Include(x => x.Violator).ThenInclude(x => x!.Branch).Include(x => x.Author)
            .Where(x => x.Date >= F.D1 && x.Date <= F.D2);
        if (F.Id is int id) q = q.Where(x => x.ViolatorId == id);
        if (F.Fil is int fil) q = q.Where(x => x.Violator!.BranchId == fil);
        else if (F.AptOnly) q = q.Where(x => x.Violator!.BranchId != 0);
        Rows = await q.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Take(2000).ToListAsync();
    }

    public IActionResult OnPost() => Redirect("/viola.php?" + StaffFilter.ToQuery(Request.Form));
}
