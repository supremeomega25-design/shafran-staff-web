using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// doska_edit.php?id= — правка задачи (автор, аудитор или уровень ≤ 2).
/// POST {id, perfomer_id, auditor_id, deadline, text, prioritet, cat, project_id}
public class DoskaEditModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public DoskaTask Item { get; set; } = null!;
    public List<Staff> StaffList { get; set; } = new();
    public List<Project> ProjectList { get; set; } = new();

    bool Can(DoskaTask t) => U.IsAdmin || t.AuthorId == Me.Id || t.AuditorId == Me.Id;

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var t = await Db.Tasks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null);
        if (t == null) return NotFound();
        if (!Can(t)) return Denied();
        Item = t;
        StaffList = await Db.Staff.AsNoTracking().Where(x => (x.IsActive && x.Access != AccessLevel.Mijoz) || x.Id == t.PerformerId || x.Id == t.AuditorId).OrderBy(x => x.FullName).ToListAsync();
        ProjectList = await Db.Projects.AsNoTracking().Where(x => x.ClosedAt == null || x.Id == t.ProjectId).OrderByDescending(x => x.Id).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, int perfomer_id, int? auditor_id, DateOnly deadline, string? text, int prioritet, int cat, int? project_id)
    {
        var t = await Db.Tasks.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null);
        if (t == null) return NotFound();
        if (!Can(t)) return Denied();
        if (!string.IsNullOrWhiteSpace(text)) t.Text = text.Trim();
        if (perfomer_id != t.PerformerId && await Db.Staff.AnyAsync(x => x.Id == perfomer_id && x.IsActive))
        {
            t.PerformerId = perfomer_id; t.ReadAt = null; t.DoneAt = null; // новый исполнитель должен заново прочитать
        }
        if (auditor_id is int a && await Db.Staff.AnyAsync(x => x.Id == a)) t.AuditorId = a;
        if (deadline != default) t.Deadline = deadline;
        t.Priority = Math.Clamp(prioritet, 1, 3);
        t.Category = cat == 2 ? TaskCategory.Dorixona : TaskCategory.Ofis;
        t.ProjectId = project_id;
        await Db.SaveChangesAsync();
        return Redirect("/index.php#t" + t.Id);
    }
}
