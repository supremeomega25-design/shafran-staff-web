using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// client_dwl_status.php — последняя загрузка каждого файла + история
public class ClientDwlStatusModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<ImportLog> Last { get; set; } = new();
    public List<ImportLog> History { get; set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        if (!U.IsManager) return Denied();
        var all = await Db.ImportLogs.AsNoTracking().OrderByDescending(x => x.Id).Take(300).ToListAsync();
        Last = all.GroupBy(x => x.FileType).Select(g => g.First()).OrderBy(x => x.FileType).ToList();
        History = all.Take(100).ToList();
        return Page();
    }
}
