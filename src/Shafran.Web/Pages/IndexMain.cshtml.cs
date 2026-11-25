using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// index_main.php — главная (по логотипу)
public class IndexMainModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public int Active { get; set; }
    public int Overdue { get; set; }
    public int NewZayavka { get; set; }
    public int Branches { get; set; }

    public async Task OnGetAsync()
    {
        var today = Clock.Today;
        var q = Db.Tasks.Where(x => x.ClosedAt == null && x.DeletedAt == null);
        if (!U.IsManager) { var me = Me.Id; q = q.Where(x => x.PerformerId == me || x.AuthorId == me || x.AuditorId == me); }
        Active = await q.CountAsync();
        Overdue = await q.CountAsync(x => x.Deadline < today);
        NewZayavka = await Db.Zayavkas.CountAsync(x => x.Status == 0);
        Branches = await Db.Branches.CountAsync(x => x.IsActive && !x.IsOffice);
    }
}
