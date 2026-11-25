using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// fin_zayavka.php — Moliya murojaatlari, карточки по дате (срок) с итогом.
/// Status: 0 yangi → менеджер «Tasdiqlash» (1) / «Rad etish» (2); по подтверждённой — «Order tuzish» (fin_new.php?id_zav=&summa_zay=&mode=1)
public class FinZayavkaModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<FinRequest> Rows { get; set; } = new();
    public bool All { get; set; }

    public async Task OnGetAsync(int? all)
    {
        All = all == 1;
        var q = Db.FinRequests.AsNoTracking().Include(x => x.Author).AsQueryable();
        if (!U.IsManager) { var me = Me.Id; q = q.Where(x => x.AuthorId == me); }
        // по умолчанию: новые и подтверждённые без ордера; ?all=1 — все
        if (!All) q = q.Where(x => x.Status == 0 || (x.Status == 1 && x.OrderId == null));
        Rows = await q.OrderByDescending(x => x.Deadline).ThenByDescending(x => x.Id).Take(1000).ToListAsync();
    }

    public async Task<IActionResult> OnPostAsync(int id, int status)
    {
        if (!U.IsManager) return Denied();
        var r = await Db.FinRequests.FindAsync(id);
        if (r != null && r.Status == 0 && status is 1 or 2)
        {
            r.Status = status; r.DecidedById = Me.Id; r.DecidedAt = Clock.Now;
            await Db.SaveChangesAsync();
        }
        return Redirect("/fin_zayavka.php");
    }

    public static string Weekday(DateOnly d) => d.DayOfWeek switch
    {
        DayOfWeek.Monday => "Dushanba", DayOfWeek.Tuesday => "Seshanba", DayOfWeek.Wednesday => "Chorshanba",
        DayOfWeek.Thursday => "Payshanba", DayOfWeek.Friday => "Juma", DayOfWeek.Saturday => "Shanba", _ => "Yakshanba"
    };
}
