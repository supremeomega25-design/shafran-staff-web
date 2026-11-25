using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// client_tab.php — отчёт клиента по всем его доступам (товары + производители + поставщики).
/// Менеджер выбирает клиента: POST {admin_view_client} (запоминается, как в оригинале).
public class ClientTabModel(AppDb db, UserCtx u, Reports reports) : AppPage(db, u)
{
    public List<Staff> Clients { get; set; } = new();
    public Staff? Client { get; set; }
    public string By { get; set; } = "products";
    public DateOnly D1 { get; set; }
    public DateOnly D2 { get; set; }
    public List<Reports.ClientRow> ByBranch { get; set; } = new();
    public List<Reports.ClientRow> Rows { get; set; } = new();
    public string? Announcement { get; set; }

    public string TabUrl(string by) => $"/client_tab.php?by={by}&d1={D1:yyyy-MM-dd}&d2={D2:yyyy-MM-dd}";

    public async Task<IActionResult> OnGetAsync(string? by, DateOnly? d1, DateOnly? d2)
    {
        if (U.IsManager) Clients = await ClientCtx.ClientsAsync(Db);
        var id = ClientCtx.ViewedClient(HttpContext, U);
        var acc = id is int cid ? await ClientCtx.AccessAsync(Db, cid) : new();
        if (!U.IsManager && acc.Count == 0) return Denied();
        if (id is int c2) Client = await Db.Staff.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c2);

        By = by is "producers" or "suppliers" ? by : "products";
        var t = Clock.Today;
        D1 = d1 ?? new DateOnly(t.Year, t.Month, 1);
        D2 = d2 ?? t;
        Announcement = await Db.Announcements.Where(x => x.Scope == "client").Select(x => x.Text).FirstOrDefaultAsync();

        if (acc.Count > 0)
        {
            var goods = await reports.ClientGoodsAsync(acc.Select(a => (a.Type, a.Code!)));
            var from = D1.ToDateTime(TimeOnly.MinValue);
            var to = D2.AddDays(1).ToDateTime(TimeOnly.MinValue);
            ByBranch = await reports.ClientByBranchAsync(goods, from, to);
            Rows = await reports.ClientAsync(By, null, from, to, goods, 2000);
        }
        return Page();
    }

    public IActionResult OnPost(string? admin_view_client, string? by, DateOnly? d1, DateOnly? d2)
    {
        if (U.IsManager && admin_view_client != null) ClientCtx.SetViewed(HttpContext, admin_view_client);
        return Redirect($"/client_tab.php?by={by}&d1={d1:yyyy-MM-dd}&d2={d2:yyyy-MM-dd}");
    }
}
