using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// viola_new.php?violator_id= — POST {violator_id, date, text, author_id}
public class ViolaNewModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<Staff> StaffList { get; set; } = new();
    public int? ViolatorId { get; set; }

    public async Task<IActionResult> OnGetAsync(int? violator_id)
    {
        if (!U.IsManager) return Denied();
        ViolatorId = violator_id;
        StaffList = await FilterLists.StaffAsync(Db, U);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int violator_id, DateOnly date, string? text)
    {
        if (!U.IsManager) return Denied();
        if (string.IsNullOrWhiteSpace(text) || !await Db.Staff.AnyAsync(x => x.Id == violator_id)) return Redirect("/viola_new.php");
        // как в оригинале: текст — «ФИЛИАЛ : текст», заведующий — заведующий филиала нарушителя (уровень 4)
        var v = await Db.Staff.AsNoTracking().Include(x => x.Branch).FirstAsync(x => x.Id == violator_id);
        var head = await Db.Staff.AsNoTracking().Where(x => x.IsActive && x.BranchId == v.BranchId && x.Access == AccessLevel.Zaveduyushiy)
            .Select(x => (int?)x.Id).FirstOrDefaultAsync();
        Db.Violations.Add(new Violation
        {
            ViolatorId = violator_id, Date = date == default ? Clock.Today : date,
            Text = (v.Branch != null ? v.Branch.Name + " : " : "") + text.Trim(),
            AuthorId = Me.Id, CreatedAt = Clock.Now, HeadId = head ?? (v.Access == AccessLevel.Zaveduyushiy ? v.Id : null)
        });
        await Db.SaveChangesAsync();
        return Redirect("/viola.php?v_id=" + violator_id);
    }
}
