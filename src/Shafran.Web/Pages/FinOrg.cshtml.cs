using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// fin_org.php — Tashkilotlar. POST {id, name}: новая или переименование; ?handler=delete {id}.
/// Список также пополняется автоматически при загрузке ORG.XML (ID = ORG.I).
public class FinOrgModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<FinOrg> Rows { get; set; } = new();
    public string? Error { get; set; }
    public string? Q { get; set; }

    public string? St { get; set; }
    public FinOrg? Edit { get; set; }

    /// как в оригинале: ?st=id|name — сортировка, ?doit=1&id= — подставить организацию в форму (новое название)
    public async Task<IActionResult> OnGetAsync(string? q, string? st, int? doit, int? id)
    {
        if (!U.IsManager) return Denied();
        Q = q; St = st;
        if (doit == 1 && id is int eid) Edit = await Db.FinOrgs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == eid);
        await LoadAsync();
        return Page();
    }

    async Task LoadAsync()
    {
        var qq = Db.FinOrgs.AsNoTracking().Where(x => !x.IsDeleted);
        if (!string.IsNullOrWhiteSpace(Q)) { var s = Q.Trim().ToLower(); qq = qq.Where(x => x.Name.ToLower().Contains(s)); }
        Rows = St == "name" ? (await qq.ToListAsync()).OrderBy(x => x.Name.Trim(), StringComparer.Ordinal).ToList() : await qq.OrderBy(x => x.Id).ToListAsync();
    }

    public async Task<IActionResult> OnPostAsync(int? id, string? name)
    {
        if (!U.IsManager) return Denied();
        if (string.IsNullOrWhiteSpace(name)) { Error = "Nomi?"; await LoadAsync(); return Page(); }
        var newId = id ?? ((await Db.FinOrgs.MaxAsync(x => (int?)x.Id) ?? 0) + 1);
        var o = await Db.FinOrgs.FindAsync(newId);
        if (o == null) Db.FinOrgs.Add(new FinOrg { Id = newId, Name = name.Trim() });
        else { o.Name = name.Trim(); o.IsDeleted = false; }
        await Db.SaveChangesAsync();
        return Redirect("/fin_org.php");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        if (!U.IsAdmin) return Denied();
        var o = await Db.FinOrgs.FindAsync(id);
        if (o != null) { o.IsDeleted = true; await Db.SaveChangesAsync(); }
        return Redirect("/fin_org.php");
    }
}
