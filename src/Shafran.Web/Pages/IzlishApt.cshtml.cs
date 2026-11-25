using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// izlish_apt.php — излишки и перемещения между аптеками. POST {filtr_fil, filtr_type, filtr_fil2}
public class IzlishAptModel(AppDb db, UserCtx u, Reports reports) : AppPage(db, u)
{
    public List<Branch> Branches { get; set; } = new();
    public List<Reports.IzlishRow> Rows { get; set; } = new();
    public string? Fil { get; set; }
    public string? Fil2 { get; set; }
    public int Type { get; set; } = 1;
    public bool Searched { get; set; }

    /// В XML аптека идёт кодом; если код не задан — по названию
    public string Code(Branch b) => b.Code ?? b.Name;

    public async Task<IActionResult> OnGetAsync(string? filtr_fil, int? filtr_type, string? filtr_fil2)
    {
        if (!U.IsManager) return Denied();
        Branches = await Db.Branches.AsNoTracking().Where(x => x.IsActive && !x.IsOffice).OrderBy(x => x.Name).ToListAsync();
        Fil = filtr_fil; Fil2 = filtr_fil2; Type = filtr_type is 2 or 3 ? filtr_type.Value : 1;
        if (filtr_type != null)
        {
            Searched = true;
            Rows = await reports.IzlishAsync(string.IsNullOrEmpty(Fil) ? null : Fil, Type, string.IsNullOrEmpty(Fil2) ? null : Fil2, Clock.Today);
        }
        return Page();
    }

    public IActionResult OnPost(string? filtr_fil, int filtr_type, string? filtr_fil2) =>
        Redirect($"/izlish_apt.php?filtr_fil={Uri.EscapeDataString(filtr_fil ?? "")}&filtr_type={filtr_type}&filtr_fil2={Uri.EscapeDataString(filtr_fil2 ?? "")}");
}
