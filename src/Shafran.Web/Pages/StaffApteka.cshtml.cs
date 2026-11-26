using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// staff_apteka.php — сотрудники по филиалам, как в оригинале: карточка филиала (телефон, категория, режим),
/// в строке — отметка последнего прихода/ухода (pr_3 — пришёл в свой филиал, pr_2 — пришёл в другой, white_round — ушёл).
public class StaffAptekaModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<(Branch Branch, List<Staff> Staff)> Groups { get; set; } = new();
    public Dictionary<int, int> ViolCount { get; set; } = new();
    public Dictionary<int, StaffLog> LastLog { get; set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        if (!U.IsHead) return Denied();
        var q = Db.Staff.AsNoTracking().Where(x => x.IsActive && x.Id != 0 && x.Access != AccessLevel.Mijoz && x.BranchId != null);
        if (!U.IsManager) { var br = Me.BranchId; q = q.Where(x => x.BranchId == br); } // заведующий — своя аптека
        var staff = await q.ToListAsync();
        var branches = await Db.Branches.AsNoTracking().Where(x => x.IsActive && x.Name != FilterLists.ClientBranchName).OrderBy(x => x.Id).ToListAsync();
        Groups = branches.Select(b => (b, staff.Where(s => s.BranchId == b.Id).OrderBy(s => (int)s.Access).ThenBy(s => s.FullName.Trim(), StringComparer.Ordinal).ToList()))
            .Where(g => g.Item2.Count > 0).ToList();
        ViolCount = await Db.Violations.GroupBy(x => x.ViolatorId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C);
        var ids = staff.Select(x => x.Id).ToList();
        // последняя отметка каждого сотрудника (выбор в памяти — переносимо для любого провайдера)
        var since = Clock.Now.AddYears(-2);
        LastLog = (await Db.StaffLogs.AsNoTracking().Include(x => x.Branch).Where(x => ids.Contains(x.StaffId) && x.Time >= since)
                .OrderByDescending(x => x.Time).ThenByDescending(x => x.Id).ToListAsync())
            .GroupBy(x => x.StaffId).ToDictionary(g => g.Key, g => g.First());
        return Page();
    }
}
