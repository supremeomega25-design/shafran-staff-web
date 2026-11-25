using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// about.php — Loyiha haqida
public class AboutModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public string Version => typeof(AboutModel).Assembly.GetName().Version?.ToString() ?? "";
    public int Users { get; set; }
    public int Branches { get; set; }
    public string? LastImport { get; set; }

    public async Task OnGetAsync()
    {
        Users = await Db.Staff.CountAsync(x => x.IsActive);
        Branches = await Db.Branches.CountAsync(x => x.IsActive);
        var l = await Db.ImportLogs.AsNoTracking().OrderByDescending(x => x.Id).FirstOrDefaultAsync();
        LastImport = l == null ? "—" : $"{l.FileType} {Fmt.Dt(l.CreatedAt)} ({l.Rows})";
    }
}
