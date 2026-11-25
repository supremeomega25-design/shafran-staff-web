using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// client_list.php — доступы клиента (Mahsulotlar / Ishlab chiqaruvchilar / Ta'minotchilar) — как в оригинале, для выбранного клиента
public class ClientListModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public Staff? Client { get; set; }
    public List<Staff> Clients { get; set; } = new();
    public Dictionary<string, List<string>> Lists { get; set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        var id = ClientCtx.ViewedClient(HttpContext, U);
        if (U.IsManager) Clients = await ClientCtx.ClientsAsync(Db);
        if (id is int cid)
        {
            Client = await Db.Staff.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cid);
            Lists = await ClientCtx.ListAsync(Db, cid);
        }
        if (!U.IsManager && Lists.Values.All(l => l.Count == 0)) return Denied();
        return Page();
    }

    public IActionResult OnPost(string? admin_view_client)
    {
        if (U.IsManager) ClientCtx.SetViewed(HttpContext, admin_view_client);
        return Redirect("/client_list.php");
    }
}
