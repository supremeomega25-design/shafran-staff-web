using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// doska_new.php — новая задача. POST {perfomer_id, deadline, text, created, prioritet}
/// + cat, auditor_id, project_id, fileToUpload, zayavka_id (создание задачи из murojaat)
public class DoskaNewModel(AppDb db, UserCtx u, IConfiguration cfg, IWebHostEnvironment env) : AppPage(db, u)
{
    public List<Staff> StaffList { get; set; } = new();
    public List<Project> ProjectList { get; set; } = new();
    public string? Text { get; set; }
    public int Cat { get; set; } = 1;
    public int? ZayavkaId { get; set; }
    public string? Error { get; set; }

    public async Task OnGetAsync(int? zayavka)
    {
        await LoadAsync();
        if (zayavka is int zid && await Db.Zayavkas.Include(x => x.Branch).FirstOrDefaultAsync(x => x.Id == zid) is { } z)
        {
            ZayavkaId = z.Id;
            Text = $"{z.Branch?.Name}:: {z.Text}";
            Cat = z.Branch?.IsOffice == true ? 1 : 2;
        }
    }

    async Task LoadAsync()
    {
        StaffList = (await Db.Staff.AsNoTracking().Where(x => x.IsActive && x.Id != 0 && x.Access != AccessLevel.Mijoz).ToListAsync())
            .OrderBy(x => x.FullName.Trim(), StringComparer.Ordinal).ToList();
        ProjectList = await Db.Projects.AsNoTracking().OrderByDescending(x => x.Id).ToListAsync();
    }

    public async Task<IActionResult> OnPostAsync(int perfomer_id, DateOnly deadline, string text, int prioritet,
        int cat, int? auditor_id, int? project_id, int? zayavka_id, IFormFile? fileToUpload)
    {
        if (string.IsNullOrWhiteSpace(text) || !await Db.Staff.AnyAsync(x => x.Id == perfomer_id && x.IsActive))
        {
            Error = U.T("Matn") + " / " + U.T("Ijrochi") + "?";
            Text = text;
            await LoadAsync();
            return Page();
        }

        var t = new DoskaTask
        {
            Text = text.Trim(),
            AuthorId = Me.Id,
            PerformerId = perfomer_id,
            AuditorId = auditor_id is int a && await Db.Staff.AnyAsync(x => x.Id == a) ? a : Me.Id,
            Deadline = deadline == default ? Clock.Today : deadline,
            CreatedAt = Clock.Now,
            Priority = Math.Clamp(prioritet == 0 ? 2 : prioritet, 1, 3),
            // формы оригинала нет поля категории: «ФИЛИАЛ:: текст» (из murojaat) — Dorixona, иначе Ofis
            Category = cat == 2 || zayavka_id != null ? TaskCategory.Dorixona : TaskCategory.Ofis,
            ProjectId = project_id,
        };

        Zayavka? z = null;
        if (zayavka_id is int zid && U.IsManager && (z = await Db.Zayavkas.FindAsync(zid)) is { Status: 0 })
        {
            t.ZayavkaId = z.Id;
            t.RequesterId = z.AuthorId;
            t.BranchId = z.BranchId;
        }

        Db.Tasks.Add(t);
        await Db.SaveChangesAsync();

        if (z != null) { z.Status = 2; z.TaskId = t.Id; z.DecidedById = Me.Id; z.DecidedAt = Clock.Now; }
        if (fileToUpload is { Length: > 0 })
        {
            var name = Path.GetFileName(fileToUpload.FileName);
            var stored = $"{t.Id}_{Guid.NewGuid():N}{Path.GetExtension(name)}";
            await using (var fs = System.IO.File.Create(Path.Combine(UploadModel.Dir(cfg, env), stored)))
                await fileToUpload.CopyToAsync(fs);
            Db.TaskFiles.Add(new TaskFile { TaskId = t.Id, FileName = name, StoredName = stored, UploadedById = Me.Id, CreatedAt = Clock.Now });
        }
        await Db.SaveChangesAsync();
        return Redirect("/index.php#" + t.Id);
    }
}
