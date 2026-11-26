using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// project.php — Loyihalar, как в оригинале: POST {text} — новый проект; список открытых проектов;
/// ?doit=1&id= — переименовать (форма), ?doit=2&id= — Yopish (закрыть). Ссылка на задачи: index.php?mode=5&project_id=
public class ProjectModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public record Row(int Id, string Name, string Author, int Total, int Closed);
    public List<Row> Rows { get; set; } = new();
    public Project? Edit { get; set; }

    public async Task<IActionResult> OnGetAsync(int? doit, int? id)
    {
        if (doit == 2 && id is int cid && U.IsManager && await Db.Projects.FindAsync(cid) is { } p)
        {
            p.ClosedAt ??= Clock.Now;
            await Db.SaveChangesAsync();
            return Redirect("/project.php");
        }
        if (doit == 1 && id is int eid && U.IsManager) Edit = await Db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == eid);
        Rows = await Db.Projects.AsNoTracking().Where(x => x.ClosedAt == null).OrderBy(x => x.Id)
            .Select(p => new Row(p.Id, p.Name, p.Author!.FullName,
                Db.Tasks.Count(t => t.ProjectId == p.Id && t.DeletedAt == null),
                Db.Tasks.Count(t => t.ProjectId == p.Id && t.DeletedAt == null && t.ClosedAt != null)))
            .ToListAsync();
        return Page();
    }

    /// POST {text} — новый проект; {text, id} — новое название проекта
    public async Task<IActionResult> OnPostAsync(string? text, int? id)
    {
        if (!U.IsManager) return Denied();
        if (!string.IsNullOrWhiteSpace(text))
        {
            if (id is int pid && await Db.Projects.FindAsync(pid) is { } p) p.Name = text.Trim();
            else Db.Projects.Add(new Project { Name = text.Trim(), AuthorId = Me.Id, CreatedAt = Clock.Now });
            await Db.SaveChangesAsync();
        }
        return Redirect("/project.php");
    }
}

/// project_add.php?id=ЗАДАЧА — окно «Loyiha +»: привязать задачу к проекту. POST {id, project_id}
public class ProjectAddModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public DoskaTask? Item { get; set; }
    public List<Project> Projects { get; set; } = new();
    public bool Saved { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        Item = await Db.Tasks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null);
        if (Item == null) return NotFound();
        Projects = await Db.Projects.AsNoTracking().Where(x => x.ClosedAt == null || x.Id == Item.ProjectId).OrderBy(x => x.Id).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, int? project_id)
    {
        var t = await Db.Tasks.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null);
        if (t == null) return NotFound();
        if (!(U.IsAdmin || t.AuthorId == Me.Id || t.AuditorId == Me.Id)) return Denied();
        t.ProjectId = project_id is int pid && await Db.Projects.AnyAsync(x => x.Id == pid) ? pid : null;
        await Db.SaveChangesAsync();
        Item = t; Saved = true;
        Projects = await Db.Projects.AsNoTracking().Where(x => x.ClosedAt == null || x.Id == t.ProjectId).OrderBy(x => x.Id).ToListAsync();
        return Page();
    }
}
