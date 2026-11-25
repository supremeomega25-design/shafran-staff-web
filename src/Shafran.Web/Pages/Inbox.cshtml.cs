using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// inbox.php — входящие запросы от аптечной программы (только админ)
public class InboxModel(AppDb db, UserCtx u, InboxService inbox) : AppPage(db, u)
{
    public List<InboundRequest> Rows { get; set; } = new();
    public string? Message { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!U.IsAdmin) return Denied();
        Rows = await Db.InboundRequests.AsNoTracking().OrderByDescending(x => x.Id).Take(300).ToListAsync();
        return Page();
    }

    /// Скачать тело запроса как есть
    public async Task<IActionResult> OnGetBodyAsync(long id)
    {
        if (!U.IsAdmin) return Denied();
        var r = await Db.InboundRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (r?.BodyFile == null) return NotFound();
        var path = Path.Combine(inbox.Dir, r.BodyFile);
        if (!System.IO.File.Exists(path)) return NotFound();
        var ext = (r.ContentType ?? "") switch
        {
            var c when c.Contains("xml") => ".xml",
            var c when c.Contains("json") => ".json",
            var c when c.Contains("zip") => ".zip",
            var c when c.StartsWith("multipart") => ".multipart.txt",
            var c when c.Contains("urlencoded") => ".form.txt",
            _ => ".bin"
        };
        return PhysicalFile(path, "application/octet-stream", $"inbox_{r.Id}{ext}");
    }

    public async Task<IActionResult> OnPostReprocessAsync(long id)
    {
        if (!U.IsAdmin) return Denied();
        Message = $"#{id}: " + await inbox.ProcessAsync(id);
        Rows = await Db.InboundRequests.AsNoTracking().OrderByDescending(x => x.Id).Take(300).ToListAsync();
        return Page();
    }
}
