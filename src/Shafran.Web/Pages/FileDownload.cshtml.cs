using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// file.php?id= — скачивание вложения задачи (с проверкой доступа)
public class FileDownloadModel(AppDb db, UserCtx u, IConfiguration cfg, IWebHostEnvironment env) : AppPage(db, u)
{
    public async Task<IActionResult> OnGetAsync(int id)
    {
        var f = await Db.TaskFiles.FindAsync(id);
        if (f == null) return NotFound();
        if (await TaskAccess.GetVisibleAsync(Db, U, f.TaskId) == null) return Denied();
        var path = Path.Combine(UploadModel.Dir(cfg, env), f.StoredName);
        if (!System.IO.File.Exists(path)) return NotFound();
        if (!new FileExtensionContentTypeProvider().TryGetContentType(f.FileName, out var ct)) ct = "application/octet-stream";
        return PhysicalFile(path, ct, f.FileName);
    }
}
