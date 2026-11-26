using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// Справочники Moliya (для выпадающих списков и подписей)
public static class FinRefs
{
    /// Счёт «2001.СЕЙФ» — по нему считается остаток наличных
    public const int SafeAccount = 2001;
    /// Ордер может подтверждать (Tasdiqlayman) уровень ≤ 3 (учредитель, директор, фин. директор)
    public static bool CanAudit(UserCtx u) => u.IsManager;
    /// Создавать ордера: уровень ≤ 3
    public static bool CanCreate(UserCtx u) => u.IsManager;

    public static string Short(string? name) => name == null ? "" : (name.IndexOf('.') is var i and >= 0 && i < 6 ? name[(i + 1)..] : name);

    public static IQueryable<FinOrder> Full(AppDb db) => db.FinOrders.AsNoTracking()
        .Include(x => x.DocType).Include(x => x.FromAccount).Include(x => x.FromOrg).Include(x => x.ToAccount).Include(x => x.ToOrg)
        .Include(x => x.Currency).Include(x => x.Article).Include(x => x.Author).Include(x => x.Auditor).Include(x => x.Cashier)
        .Where(x => x.DeletedAt == null);

    public record SafeLine(string Currency, decimal In, decimal Out) { public decimal Rest => In - Out; }

    /// Остаток в сейфе (2001) на дату по валютам: приход (to = 2001) − расход (from = 2001), только подтверждённые
    public static async Task<List<SafeLine>> SafeAsync(AppDb db, DateOnly upTo)
    {
        var q = db.FinOrders.AsNoTracking().Where(x => x.DeletedAt == null && x.AuditedAt != null && x.Date <= upTo);
        var inc = await q.Where(x => x.ToAccountId == SafeAccount).GroupBy(x => x.CurrencyId).Select(g => new { g.Key, S = g.Sum(x => x.Amount) }).ToListAsync();
        var outc = await q.Where(x => x.FromAccountId == SafeAccount).GroupBy(x => x.CurrencyId).Select(g => new { g.Key, S = g.Sum(x => x.Amount) }).ToListAsync();
        var cur = await db.Currencies.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        return cur.Select(c => new SafeLine(c.Name, inc.FirstOrDefault(x => x.Key == c.Id)?.S ?? 0, outc.FirstOrDefault(x => x.Key == c.Id)?.S ?? 0))
            .Where(x => x.In != 0 || x.Out != 0).ToList();
    }
}

/// fin.php — Orderlar ruyxati. POST {filtr_date1, filtr_date2}, GET ?sort=&filtr_date1=&filtr_date2=
/// POST ?handler=audit {id} — «Tasdiqlayman»; ?handler=cash {id} — kassir; ?handler=delete {id}
public class FinModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public DateOnly D1 { get; set; }
    public DateOnly D2 { get; set; }
    public string? Sort { get; set; }
    public List<FinOrder> Rows { get; set; } = new();
    public List<FinRefs.SafeLine> Safe { get; set; } = new();
    public List<CashPlace> Places { get; set; } = new();

    // «Итоговый чек» оригинала — по сейфу (2001.СЕЙФ) в СУМ, только подтверждённые ордера
    public decimal Start { get; set; }      // На начало (за период) — остаток до filtr_date1
    public decimal Out { get; set; }        // Сумма расходов (за период) — из сейфа
    public decimal In { get; set; }         // Сумма приходов (за период) — в сейф
    public decimal End => Start + In - Out; // На конец (за период)
    public decimal Other => Places.Sum(x => x.Amount);  // Прочие
    public decimal SafeCash => End - Other; // Сейф
    public DateTime? PlacesUpdated { get; set; }
    public string? PlacesUpdatedBy { get; set; }

    public async Task<IActionResult> OnGetAsync(string? sort, DateOnly? filtr_date1, DateOnly? filtr_date2, int? mode, int? id, int? aud)
    {
        if (!U.IsManager) return Denied();
        // «Tasdiqlayman» — ссылка оригинала fin.php?mode=1&id=&aud=
        if (mode == 1 && id is int oid)
        {
            if (!FinRefs.CanAudit(U)) return Denied();
            var o = await Db.FinOrders.FirstOrDefaultAsync(x => x.Id == oid && x.DeletedAt == null);
            if (o != null && o.AuditedAt == null) { o.AuditorId = Me.Id; o.AuditedAt = Clock.Now; await Db.SaveChangesAsync(); }
            var back = Request.Headers.Referer.ToString();
            return Redirect(Uri.TryCreate(back, UriKind.Absolute, out var bu) && bu.AbsolutePath == "/fin.php" ? bu.PathAndQuery : "/fin.php");
        }
        (D1, D2) = Range(filtr_date1, filtr_date2);
        Sort = sort;
        Rows = await Query(Db, D1, D2, sort).ToListAsync();
        Safe = await FinRefs.SafeAsync(Db, D2);

        const int sum = 1; // СУМ
        var safe = Db.FinOrders.AsNoTracking().Where(x => x.DeletedAt == null && x.AuditedAt != null && x.CurrencyId == sum);
        var before = safe.Where(x => x.Date < D1);
        Start = await before.Where(x => x.ToAccountId == FinRefs.SafeAccount).SumAsync(x => x.Amount)
              - await before.Where(x => x.FromAccountId == FinRefs.SafeAccount).SumAsync(x => x.Amount);
        var period = safe.Where(x => x.Date >= D1 && x.Date <= D2);
        In = await period.Where(x => x.ToAccountId == FinRefs.SafeAccount).SumAsync(x => x.Amount);
        Out = await period.Where(x => x.FromAccountId == FinRefs.SafeAccount).SumAsync(x => x.Amount);

        Places = await FinCashUpdaterModel.PlacesAsync(Db);
        var last = Places.Where(x => x.Code != "podotchet").OrderByDescending(x => x.UpdatedAt).FirstOrDefault();
        PlacesUpdated = last?.UpdatedAt;
        if (last?.UpdatedById is int by) PlacesUpdatedBy = await Db.Staff.Where(x => x.Id == by).Select(x => x.FullName).FirstOrDefaultAsync();
        return Page();
    }

    public IActionResult OnPost(DateOnly? filtr_date1, DateOnly? filtr_date2)
    {
        var (a, b) = Range(filtr_date1, filtr_date2);
        return Redirect($"/fin.php?filtr_date1={a:yyyy-MM-dd}&filtr_date2={b:yyyy-MM-dd}");
    }

    public async Task<IActionResult> OnPostAuditAsync(int id, string? back)
    {
        if (!FinRefs.CanAudit(U)) return Denied();
        var o = await Db.FinOrders.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null);
        if (o != null && o.AuditedAt == null) { o.AuditorId = Me.Id; o.AuditedAt = Clock.Now; await Db.SaveChangesAsync(); }
        return Redirect(Back(back));
    }

    public async Task<IActionResult> OnPostCashAsync(int id, string? back)
    {
        if (!U.IsManager) return Denied();
        var o = await Db.FinOrders.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null);
        if (o != null && o.CashedAt == null) { o.CashierId = Me.Id; o.CashedAt = Clock.Now; await Db.SaveChangesAsync(); }
        return Redirect(Back(back));
    }

    /// Удаление: только неподтверждённый ордер, автор или уровень ≤ 2
    public async Task<IActionResult> OnPostDeleteAsync(int id, string? back)
    {
        var o = await Db.FinOrders.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null);
        if (o == null) return Redirect(Back(back));
        if (o.AuditedAt != null || !(U.IsAdmin || o.AuthorId == Me.Id)) return Denied();
        o.DeletedAt = Clock.Now;
        await Db.SaveChangesAsync();
        return Redirect(Back(back));
    }

    static string Back(string? back) => back != null && back.StartsWith("/fin.php") ? back : "/fin.php";

    public static (DateOnly, DateOnly) Range(DateOnly? a, DateOnly? b)
    {
        var t = Clock.Today;
        return (a ?? t, b ?? t); // как на оригинале: по умолчанию — сегодня
    }

    public static IQueryable<FinOrder> Query(AppDb db, DateOnly d1, DateOnly d2, string? sort)
    {
        var q = FinRefs.Full(db).Where(x => x.Date >= d1 && x.Date <= d2);
        return sort switch
        {
            "id" => q.OrderBy(x => x.Id),
            "document" => q.OrderBy(x => x.DocTypeId).ThenByDescending(x => x.Id),
            "date" => q.OrderBy(x => x.Date).ThenBy(x => x.Id),
            "from_schet" => q.OrderBy(x => x.FromAccountId).ThenByDescending(x => x.Id),
            "from_org" => q.OrderBy(x => x.FromOrg!.Name).ThenByDescending(x => x.Id),
            "to_schet" => q.OrderBy(x => x.ToAccountId).ThenByDescending(x => x.Id),
            "to_org" => q.OrderBy(x => x.ToOrg!.Name).ThenByDescending(x => x.Id),
            "valyuta" => q.OrderBy(x => x.CurrencyId).ThenByDescending(x => x.Id),
            "summa" => q.OrderByDescending(x => x.Amount),
            "statya" => q.OrderBy(x => x.ArticleId).ThenByDescending(x => x.Id),
            "author" => q.OrderBy(x => x.Author!.FullName).ThenByDescending(x => x.Id),
            "status" => q.OrderBy(x => x.AuditedAt == null ? 0 : 1).ThenByDescending(x => x.Id),
            _ => q.OrderByDescending(x => x.Id)
        };
    }

    public static string Status(FinOrder o) =>
        o.AuditedAt != null ? "Auditor: " + o.Auditor?.FullName : "";
}

/// download_csv.php — экспорт подтверждённых ордеров в CSV (UTF-8 с BOM, разделитель ;)
public class DownloadCsvModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public async Task<IActionResult> OnGetAsync(DateOnly? filtr_date1, DateOnly? filtr_date2)
    {
        if (!U.IsManager) return Denied();
        var (a, b) = FinModel.Range(filtr_date1, filtr_date2);
        var rows = await FinModel.Query(Db, a, b, "id").Where(x => x.AuditedAt != null).ToListAsync();
        var sb = new StringBuilder();
        sb.AppendLine("ID;Документ;Дата;Откуда-счет;Откуда-организация;Куда-счет;Куда-организация;Валюта;Сумма;Комментарии;Статья;Автор;Статус");
        static string E(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        foreach (var o in rows)
            sb.AppendLine(string.Join(";", o.Id, E(o.DocType?.Name), o.Date.ToString("yyyy-MM-dd"), E(o.FromAccount?.Name), E(o.FromOrg?.Name),
                E(o.ToAccount?.Name), E(o.ToOrg?.Name), E(o.Currency?.Name), o.Amount.ToString(CultureInfo.InvariantCulture), E(o.Comment),
                E(o.Article?.Name), E(o.Author?.FullName), E(FinModel.Status(o))));
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"orders_{a:yyyyMMdd}_{b:yyyyMMdd}.csv");
    }
}

/// download_xml.php — экспорт подтверждённых ордеров в XML (ID справочников — как в учётной программе)
public class DownloadXmlModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public async Task<IActionResult> OnGetAsync(DateOnly? filtr_date1, DateOnly? filtr_date2)
    {
        if (!U.IsManager) return Denied();
        var (a, b) = FinModel.Range(filtr_date1, filtr_date2);
        var rows = await FinModel.Query(Db, a, b, "id").Where(x => x.AuditedAt != null).ToListAsync();
        static string I(int? v) => v?.ToString(CultureInfo.InvariantCulture) ?? "";
        var x = new XDocument(new XElement("ORDERS", rows.Select(o => new XElement("ORDER",
            new XAttribute("ID", o.Id), new XAttribute("DOC", o.DocTypeId), new XAttribute("DATE", o.Date.ToString("yyyy-MM-dd")),
            new XAttribute("FROM_SCHET", I(o.FromAccountId)), new XAttribute("FROM_ORG", I(o.FromOrgId)),
            new XAttribute("TO_SCHET", I(o.ToAccountId)), new XAttribute("TO_ORG", I(o.ToOrgId)),
            new XAttribute("VALYUTA", o.CurrencyId), new XAttribute("SUMMA", o.Amount.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("STATYA", I(o.ArticleId)), new XAttribute("COMMENT", o.Comment ?? ""),
            new XAttribute("AUTHOR", o.Author?.FullName ?? ""), new XAttribute("AUDITOR", o.Auditor?.FullName ?? "")))));
        return File(Encoding.UTF8.GetBytes(x.Declaration + x.ToString()), "application/xml; charset=utf-8", $"orders_{a:yyyyMMdd}_{b:yyyyMMdd}.xml");
    }
}
