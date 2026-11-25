using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// staff_apteka.php — сотрудники, сгруппированные по аптекам
public class StaffAptekaModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<IGrouping<string, Staff>> Groups { get; set; } = new();
    public Dictionary<int, int> ViolCount { get; set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        if (!U.IsHead) return Denied();
        var q = Db.Staff.AsNoTracking().Include(x => x.Branch).Where(x => x.IsActive);
        if (!U.IsManager) { var br = Me.BranchId; q = q.Where(x => x.BranchId == br); } // заведующий — своя аптека
        var staff = await q.OrderBy(x => x.BranchId).ThenBy(x => x.FullName).ToListAsync();
        Groups = staff.GroupBy(x => x.Branch?.Name ?? "—").ToList();
        ViolCount = await Db.Violations.GroupBy(x => x.ViolatorId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C);
        return Page();
    }
}
