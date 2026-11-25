using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// filials.php — Filiallar (уровень ≤ 2). POST {name} — новый филиал; POST ?handler=save {...} — правка строки.
public class FilialsModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<Branch> Rows { get; set; } = new();
    public int? Edit { get; set; }

    public async Task<IActionResult> OnGetAsync(int? edit)
    {
        if (!U.IsAdmin) return Denied();
        Edit = edit;
        Rows = await Db.Branches.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? name)
    {
        if (!U.IsAdmin) return Denied();
        if (string.IsNullOrWhiteSpace(name)) return Redirect("/filials.php");
        var id = (await Db.Branches.MaxAsync(x => (int?)x.Id) ?? -1) + 1;
        Db.Branches.Add(new Branch { Id = id, Name = name.Trim() });
        await Db.SaveChangesAsync();
        return Redirect("/filials.php?edit=" + id + "#f" + id);
    }

    public async Task<IActionResult> OnPostSaveAsync(int id, string? name, string? code, string? lat, string? lng, string? phone,
        string? category, string? mode, bool isActive, bool isOffice)
    {
        if (!U.IsAdmin) return Denied();
        var b = await Db.Branches.FindAsync(id);
        if (b == null) return NotFound();
        if (!string.IsNullOrWhiteSpace(name)) b.Name = name.Trim();
        b.Code = string.IsNullOrWhiteSpace(code) ? null : code.Trim();
        static double? P(string? s) => double.TryParse(s?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v != 0 ? v : null;
        b.Lat = P(lat); b.Lng = P(lng);
        b.Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        b.Category = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
        (b.WorkStart, b.WorkEnd) = StaffInfoModel.ParseMode(mode);
        b.IsActive = isActive; b.IsOffice = isOffice;
        await Db.SaveChangesAsync();
        return Redirect("/filials.php#f" + id);
    }
}
