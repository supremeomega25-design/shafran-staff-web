using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// Savdo. Права как в оригинале: уровень ≤ 3 — все аптеки; 4–6 — только своя аптека.
public abstract class SalesPage(AppDb db, UserCtx u) : AppPage(db, u)
{
    /// Для уровня ≥ 4 ограничивает отчёты своей аптекой. false — если у сотрудника нет аптеки с кодом FOM.
    protected async Task<bool> RestrictAsync(Reports r)
    {
        if (U.IsManager) return true;
        var code = await Db.Branches.AsNoTracking().Where(x => x.Id == Me.BranchId).Select(x => x.Code).FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(code)) return false;
        r.OnlyBranch = code;
        return true;
    }

    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public string? SortMode { get; set; }

    /// С начала месяца по сегодня (?d1=&d2= — произвольный период)
    protected (DateTime from, DateTime to) Period(DateOnly? d1, DateOnly? d2)
    {
        var t = Clock.Today;
        From = d1 ?? new DateOnly(t.Year, t.Month, 1);
        To = d2 ?? t;
        return (From.ToDateTime(TimeOnly.MinValue), To.AddDays(1).ToDateTime(TimeOnly.MinValue));
    }

    protected List<SalesRow> Sort(List<SalesRow> rows) => SortMode switch
    {
        "name" or "staff_name" => rows.OrderBy(x => x.Name.Trim(), StringComparer.Ordinal).ToList(),
        "profit" => rows.OrderByDescending(x => x.Profit).ToList(),
        _ => rows.OrderByDescending(x => x.Sale).ToList()
    };
}

/// sales.php — по аптекам: последний загруженный день SALE и с начала его месяца.
/// POST {fileToUpload} — загрузка SALE.XML (уровень ≤ 2 или Extra = 66), как на оригинале.
public class SalesModel(AppDb db, UserCtx u, Reports r, XmlImporter imp, ILogger<SalesModel> log) : SalesPage(db, u)
{
    /// как в оригинале: таблица на каждый день месяца последней загрузки SALE (новые дни сверху)
    public List<(DateOnly day, List<SalesRow> rows)> Days { get; set; } = new();
    public DateOnly? LastDay { get; set; }
    [TempData] public string? Msg { get; set; }

    public async Task<IActionResult> OnGetAsync(DateOnly? d1, DateOnly? d2)
    {
        if (!await RestrictAsync(r)) return Denied();
        LastDay = await r.LastSaleDayAsync();
        var last = LastDay ?? Clock.Today;
        var (a, b) = Period(d1 ?? new DateOnly(last.Year, last.Month, 1), d2 ?? last);
        Days = await r.ByBranchDailyAsync(a, b);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(IFormFile? fileToUpload, CancellationToken ct)
    {
        if (!U.CanUploadSales) return Denied();
        if (fileToUpload is not { Length: > 0 }) { Msg = "Fayl tanlanmadi"; return Redirect("/sales.php"); }
        try
        {
            await using var st = fileToUpload.OpenReadStream();
            var n = await imp.ImportAsync("SALE", st, Me.Id, ct);
            Msg = $"SALE.XML: {n} qator yuklandi";
        }
        catch (Exception ex) { log.LogWarning(ex, "sales.php upload"); Msg = "Xato: " + ex.Message; }
        return Redirect("/sales.php");
    }
}

/// sales_by_staff_month.php — по сотрудникам с начала месяца, ?sort_mode=
public class SalesByStaffMonthModel(AppDb db, UserCtx u, Reports r) : SalesPage(db, u)
{
    public List<SalesRow> Rows { get; set; } = new();
    public async Task<IActionResult> OnGetAsync(string? sort_mode, DateOnly? d1, DateOnly? d2)
    {
        if (!await RestrictAsync(r)) return Denied();
        SortMode = sort_mode;
        var (a, b) = Period(d1, d2);
        Rows = Sort(await r.ByStaffAsync(a, b));
        return Page();
    }
}

/// sales_by_staff.php — как в оригинале: таблица на каждый день месяца (новые сверху), ?sort_mode=staff_name|sum_staff
public class SalesByStaffModel(AppDb db, UserCtx u, Reports r) : SalesPage(db, u)
{
    public List<(DateOnly day, List<SalesRow> rows)> Days { get; set; } = new();
    public async Task<IActionResult> OnGetAsync(string? sort_mode, DateOnly? d1, DateOnly? d2)
    {
        if (!await RestrictAsync(r)) return Denied();
        SortMode = sort_mode;
        var last = await r.LastSaleDayAsync() ?? Clock.Today;
        var (a, b) = Period(d1 ?? new DateOnly(last.Year, last.Month, 1), d2 ?? last);
        Days = (await r.ByStaffEachDayAsync(a, b)).Select(x => (x.day, Sort(x.rows))).ToList();
        return Page();
    }
}

/// sales_monthly.php — как в оригинале: последние 12 месяцев (новые слева), «Yillik», ?sort_mode=agoN — по месяцу N назад;
/// графики: линия итогов по месяцам (без текущего) и столбцы «Yillik» по аптекам.
public class SalesMonthlyModel(AppDb db, UserCtx u, Reports r) : SalesPage(db, u)
{
    /// месяцы: [0] — текущий, [11] — 11 месяцев назад
    public List<DateOnly> Months { get; set; } = new();
    public List<(string name, decimal[] sale)> Rows { get; set; } = new();
    public string LineJson { get; set; } = "[]";
    public string BarJson { get; set; } = "[]";

    public async Task<IActionResult> OnGetAsync(string? sort_mode)
    {
        if (!await RestrictAsync(r)) return Denied();
        SortMode = sort_mode;
        var (months, rows) = await r.MonthlyAsync(Clock.Today);   // по возрастанию
        Months = Enumerable.Reverse(months).ToList();
        Rows = rows.Select(x => (x.name, Enumerable.Reverse(x.sale).ToArray())).ToList();
        if (sort_mode != null && sort_mode.StartsWith("ago") && int.TryParse(sort_mode[3..], out var k) && k is >= 0 and < 12)
            Rows = Rows.OrderByDescending(x => x.sale[k]).ToList();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        // линия: месяцы от старого к новому, без текущего (как в оригинале)
        LineJson = "[" + string.Join(", ", Enumerable.Range(1, 11).Reverse().Select(i =>
            $"['{Months[i].ToString("MMM yyyy", inv)}', {Rows.Sum(x => x.sale[i]).ToString("0.##", inv)}]")) + "]";
        BarJson = "[" + string.Join(", ", Rows.Select(x =>
            $"[{System.Text.Json.JsonSerializer.Serialize(x.name.Replace("\"", ""))}, {x.sale.Sum().ToString("0.##", inv)}]")) + "]";
        return Page();
    }
}
