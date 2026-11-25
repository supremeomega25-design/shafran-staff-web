using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// fin_cash_updater.php — Prochiylarni yangilash: наличные в местах «Прочие» (вводятся вручную, показываются в итоге fin.php).
/// POST {place_id[], name[], amount[], sort[]}; пустое имя у существующего места — удалить; последняя строка — новое место.
public class FinCashUpdaterModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<CashPlace> Rows { get; set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        if (!U.IsManager) return Denied();
        Rows = await Db.CashPlaces.AsNoTracking().OrderBy(x => x.Sort).ThenBy(x => x.Id).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int[] place_id, string?[] name, string?[] amount, int[] sort)
    {
        if (!U.IsManager) return Denied();
        var all = await Db.CashPlaces.ToDictionaryAsync(x => x.Id);
        for (var i = 0; i < place_id.Length && i < name.Length; i++)
        {
            var nm = name[i]?.Trim();
            decimal.TryParse((i < amount.Length ? amount[i] : null)?.Replace(" ", "").Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var sum);
            var so = i < sort.Length ? sort[i] : 0;
            if (place_id[i] > 0 && all.TryGetValue(place_id[i], out var p))
            {
                if (string.IsNullOrEmpty(nm)) { Db.CashPlaces.Remove(p); continue; }
                if (p.Name != nm || p.Amount != sum || p.Sort != so) { p.Name = nm; p.Amount = sum; p.Sort = so; p.UpdatedAt = Clock.Now; }
            }
            else if (!string.IsNullOrEmpty(nm))
                Db.CashPlaces.Add(new CashPlace { Name = nm, Amount = sum, Sort = so, UpdatedAt = Clock.Now });
        }
        await Db.SaveChangesAsync();
        return Redirect("/fin_cash_updater.php");
    }
}
