using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// project.php — проекты. POST {text}. Ссылка: index.php?mode=0&project_id=
public class ProjectModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public record Row(int Id, string Name, string Author, int Total, int Closed);
    public List<Row> Rows { get; set; } = new();

    public async Task OnGetAsync()
    {
        Rows = await Db.Projects.AsNoTracking().OrderByDescending(x => x.Id)
            .Select(p => new Row(p.Id, p.Name, p.Author!.FullName,
                Db.Tasks.Count(t => t.ProjectId == p.Id && t.DeletedAt == null),
                Db.Tasks.Count(t => t.ProjectId == p.Id && t.DeletedAt == null && t.ClosedAt != null)))
            .ToListAsync();
    }

    public async Task<IActionResult> OnPostAsync(string? text)
    {
        if (!U.IsManager) return Denied();
        if (!string.IsNullOrWhiteSpace(text))
        {
            Db.Projects.Add(new Project { Name = text.Trim(), AuthorId = Me.Id, CreatedAt = Clock.Now });
            await Db.SaveChangesAsync();
        }
        return Redirect("/project.php");
    }
}
