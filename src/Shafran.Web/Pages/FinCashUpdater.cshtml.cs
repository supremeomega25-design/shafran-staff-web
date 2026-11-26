using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// fin_cash_updater.php — «Обновите данные», как в оригинале: POST {samar1, samar2, samar3, samar4, podotchet (скрыто), plastik, kass_depoz}.
/// «Подотчет» не вводится — считается из Podotchet (subreport.php): выдано − возвращено.
public class FinCashUpdaterModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    /// Поля формы оригинала: (имя поля, подпись) в порядке показа
    public static readonly (string Code, string Name)[] Fields =
    {
        ("samar1", "Самарканд"), ("samar2", "Самарканд 2"), ("samar3", "Кадышева 1"), ("samar4", "Кадышева 2"),
        ("podotchet", "Подотчет"), ("plastik", "Пластик"), ("kass_depoz", "Кассовый депозит")
    };

    public Dictionary<string, decimal> Values { get; set; } = new();

    /// Места «Прочие» с текущими суммами (Подотчет — из subreport), в порядке оригинала
    public static async Task<List<CashPlace>> PlacesAsync(AppDb db)
    {
        var all = await db.CashPlaces.ToListAsync();
        var added = false;
        for (var i = 0; i < Fields.Length; i++)
        {
            var (code, name) = Fields[i];
            var p = all.FirstOrDefault(x => x.Code == code) ?? all.FirstOrDefault(x => x.Code == null && x.Name == name);
            if (p == null) { p = new CashPlace { Code = code, Name = name, Sort = i, UpdatedAt = Clock.Now }; db.CashPlaces.Add(p); all.Add(p); added = true; }
            else if (p.Code != code || p.Sort != i) { p.Code = code; p.Sort = i; added = true; }
        }
        if (added) await db.SaveChangesAsync();
        var pod = all.First(x => x.Code == "podotchet");
        pod.Amount = await db.SubReports.SumAsync(x => x.Type == 1 ? x.Amount : -x.Amount);
        return all.Where(x => x.Code != null).OrderBy(x => x.Sort).ToList();
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!U.IsManager) return Denied();
        Values = (await PlacesAsync(Db)).ToDictionary(x => x.Code!, x => x.Amount);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!U.IsManager) return Denied();
        var places = await PlacesAsync(Db);
        foreach (var p in places.Where(x => x.Code != "podotchet"))
            if (decimal.TryParse(Request.Form[p.Code!].ToString().Replace(" ", ""), System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var v))
            { p.Amount = v; p.UpdatedAt = Clock.Now; p.UpdatedById = Me.Id; }
        await Db.SaveChangesAsync();
        return Redirect("/fin.php");
    }
}
