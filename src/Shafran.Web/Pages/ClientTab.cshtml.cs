using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// client_tab.php — Jadval, как в оригинале:
///  • менеджер выбирает клиента: POST {admin_view_client} (запоминается);
///  • «Mijoz: …», «Ruxsat: …», фильтр {filtr_fil (аптека, код ORG), filtr_tovar, filtr_proizvoditel, period: tek|prosh, client_filtr};
///  • после «Filtrlash» — таблица: Filial, Mahsulot, Ishlab chiqaruvchi, Ta'minotchilar, Kirim/Sotish/Qoldiq (soni, sum.).
public class ClientTabModel(AppDb db, UserCtx u, Reports reports) : AppPage(db, u)
{
    public List<Staff> Clients { get; set; } = new();
    public Staff? Client { get; set; }
    public string? Announcement { get; set; }
    public string AccessTitle { get; set; } = "";
    public List<(string Code, string Name)> BranchOpts { get; set; } = new();
    public List<(string Code, string Name)> GoodOpts { get; set; } = new();
    public List<(string Code, string Name)> ProducerOpts { get; set; } = new();
    public bool Filtered { get; set; }
    public string? Fil { get; set; }
    public string? Tovar { get; set; }
    public string? Proizvoditel { get; set; }
    public string Period { get; set; } = "tek";
    public List<Reports.TabRow> Rows { get; set; } = new();

    static string? V(string? s) => string.IsNullOrEmpty(s) || s == "NOT" ? null : s;

    public async Task<IActionResult> OnGetAsync(string? filtr_fil, string? filtr_tovar, string? filtr_proizvoditel, string? period, int? f)
    {
        if (U.IsManager) Clients = await ClientCtx.ClientsAsync(Db);
        var id = ClientCtx.ViewedClient(HttpContext, U);
        var acc = id is int cid ? await ClientCtx.AccessAsync(Db, cid) : new();
        if (!U.IsManager && acc.Count == 0) return Denied();
        if (id is int c2) Client = await Db.Staff.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c2);
        Announcement = (await Db.Announcements.AsNoTracking().FirstOrDefaultAsync(x => x.Scope == "client"))?.For(U.Lang);
        if (Client == null || acc.Count == 0) return Page();

        AccessTitle = string.Join(", ", acc.Select(a => a.Type).Distinct().Select(t => t switch
        {
            "good" => "Mahsulotlar bo'yicha", "producer" => "Ishlab chiqaruvchilar bo'yicha", _ => "Ta'minotchilar bo'yicha"
        }).Distinct());
        var goods = await reports.ClientGoodsAsync(acc.Select(a => (a.Type, a.Code!)));

        // списки фильтра: аптеки (коды ORG), товары клиента, производители
        var branchCodes = await Db.Branches.AsNoTracking().Where(x => x.Code != null).Select(x => new { x.Code, x.Name }).ToListAsync();
        var codes = branchCodes.Select(x => x.Code!).ToList();
        var orgNames = (await Db.ImpOrgs.AsNoTracking().Where(x => codes.Contains(x.Code)).Select(x => new { x.Code, x.Name }).ToListAsync())
            .GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.First().Name.Trim());
        BranchOpts = branchCodes.Select(b => (b.Code!, orgNames.GetValueOrDefault(b.Code!) ?? b.Name))
            .OrderBy(x => x.Item2.Contains('"')).ThenBy(x => x.Item2, StringComparer.Ordinal).ToList();
        var gl = goods.ToList();
        GoodOpts = (await Db.ImpGoods.AsNoTracking().Where(x => gl.Contains(x.Code)).Select(x => new { x.Code, x.Name }).ToListAsync())
            .GroupBy(x => x.Code).Select(g => (g.Key, g.First().Name.Trim())).OrderBy(x => x.Item2, StringComparer.Ordinal).ToList();
        ProducerOpts = (await Db.ImpProducers.AsNoTracking().Select(x => new { x.Code, x.Name }).ToListAsync())
            .GroupBy(x => x.Code).Select(g => (g.Key, g.First().Name.Trim())).OrderBy(x => x.Item2, StringComparer.Ordinal).ToList();

        Filtered = f == 1;
        Fil = V(filtr_fil); Tovar = V(filtr_tovar); Proizvoditel = V(filtr_proizvoditel); Period = period == "prosh" ? "prosh" : "tek";
        if (Filtered)
        {
            var t = Clock.Today; var m1 = new DateOnly(t.Year, t.Month, 1);
            var from = (Period == "prosh" ? m1.AddMonths(-1) : m1).ToDateTime(TimeOnly.MinValue);
            var to = (Period == "prosh" ? m1 : m1.AddMonths(1)).ToDateTime(TimeOnly.MinValue);
            Rows = await reports.ClientTabAsync(goods, Fil, Tovar, Proizvoditel, from, to);
        }
        return Page();
    }

    public IActionResult OnPost(string? admin_view_client, string? filtr_fil, string? filtr_tovar, string? filtr_proizvoditel, string? period, string? client_filtr)
    {
        if (U.IsManager && admin_view_client != null) { ClientCtx.SetViewed(HttpContext, admin_view_client); return Redirect("/client_tab.php"); }
        if (U.IsManager && client_filtr != null) ClientCtx.SetViewed(HttpContext, client_filtr);
        string E(string? s) => Uri.EscapeDataString(s ?? "NOT");
        return Redirect($"/client_tab.php?f=1&filtr_fil={E(filtr_fil)}&filtr_tovar={E(filtr_tovar)}&filtr_proizvoditel={E(filtr_proizvoditel)}&period={E(period ?? "tek")}");
    }
}
