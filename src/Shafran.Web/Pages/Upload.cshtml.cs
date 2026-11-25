using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// upload.php?id=&lang= — вложения к задаче. POST {fileToUpload, id, lang}
public class UploadModel(AppDb db, UserCtx u, IConfiguration cfg, IWebHostEnvironment env) : AppPage(db, u)
{
    public int TaskId { get; set; }
    public bool Done { get; set; }
    public string? Error { get; set; }
    public List<TaskFile> Files { get; set; } = new();

    public static string Dir(IConfiguration cfg, IWebHostEnvironment env)
    {
        var d = cfg["Upload:Dir"] ?? "uploads";
        if (!Path.IsPathRooted(d)) d = Path.Combine(env.ContentRootPath, d);
        Directory.CreateDirectory(d);
        return d;
    }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        if (await TaskAccess.GetVisibleAsync(Db, U, id) == null) return Denied();
        TaskId = id;
        await LoadFiles();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, IFormFile? fileToUpload)
    {
        if (await TaskAccess.GetVisibleAsync(Db, U, id) == null) return Denied();
        TaskId = id;
        if (fileToUpload == null || fileToUpload.Length == 0) Error = "Fayl tanlanmagan";
        else
        {
            var name = Path.GetFileName(fileToUpload.FileName);
            var stored = $"{id}_{Guid.NewGuid():N}{Path.GetExtension(name)}";
            await using (var fs = System.IO.File.Create(Path.Combine(Dir(cfg, env), stored)))
                await fileToUpload.CopyToAsync(fs);
            Db.TaskFiles.Add(new TaskFile { TaskId = id, FileName = name, StoredName = stored, UploadedById = Me.Id, CreatedAt = Clock.Now });
            await Db.SaveChangesAsync();
            Done = true;
        }
        await LoadFiles();
        return Page();
    }

    async Task LoadFiles() =>
        Files = await Db.TaskFiles.AsNoTracking().Where(x => x.TaskId == TaskId).OrderBy(x => x.Id).ToListAsync();
}
