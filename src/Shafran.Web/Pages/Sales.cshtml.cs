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
        "name" => rows.OrderBy(x => x.Name).ToList(),
        "profit" => rows.OrderByDescending(x => x.Profit).ToList(),
        _ => rows.OrderByDescending(x => x.Sale).ToList()
    };
}

/// sales.php — по аптекам: последний загруженный день SALE и с начала его месяца.
/// POST {fileToUpload} — загрузка SALE.XML (уровень ≤ 2 или Extra = 66), как на оригинале.
public class SalesModel(AppDb db, UserCtx u, Reports r, XmlImporter imp, ILogger<SalesModel> log) : SalesPage(db, u)
{
    public List<SalesRow> Rows { get; set; } = new();
    public List<SalesRow> Day { get; set; } = new();
    public DateOnly? LastDay { get; set; }
    [TempData] public string? Msg { get; set; }

    public async Task<IActionResult> OnGetAsync(DateOnly? d1, DateOnly? d2)
    {
        if (!await RestrictAsync(r)) return Denied();
        LastDay = await r.LastSaleDayAsync();
        var last = LastDay ?? Clock.Today;
        var (a, b) = Period(d1 ?? new DateOnly(last.Year, last.Month, 1), d2 ?? last);
        Rows = await r.ByBranchAsync(a, b);
        if (d1 == null && d2 == null && LastDay != null)
            Day = await r.ByBranchAsync(last.ToDateTime(TimeOnly.MinValue), last.AddDays(1).ToDateTime(TimeOnly.MinValue));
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

/// sales_by_staff.php — сотрудник × день, ?sort_mode=
public class SalesByStaffModel(AppDb db, UserCtx u, Reports r) : SalesPage(db, u)
{
    public List<DateOnly> Days { get; set; } = new();
    public List<(string name, Dictionary<DateOnly, (decimal sale, decimal profit)> cells, decimal total, decimal profit)> Rows { get; set; } = new();
    public async Task<IActionResult> OnGetAsync(string? sort_mode, DateOnly? d1, DateOnly? d2)
    {
        if (!await RestrictAsync(r)) return Denied();
        SortMode = sort_mode;
        // как на оригинале: по умолчанию — последний загруженный день
        var last = await r.LastSaleDayAsync() ?? Clock.Today;
        var (a, b) = Period(d1 ?? last, d2 ?? last);
        (Days, Rows) = await r.ByStaffDailyAsync(a, b);
        Rows = sort_mode switch
        {
            "name" => Rows.OrderBy(x => x.name).ToList(),
            "profit" => Rows.OrderByDescending(x => x.profit).ToList(),
            _ => Rows
        };
        return Page();
    }
}

/// sales_monthly.php — последние 12 месяцев (Google Charts), ?sort_mode=sale|profit
public class SalesMonthlyModel(AppDb db, UserCtx u, Reports r) : SalesPage(db, u)
{
    public List<DateOnly> Months { get; set; } = new();
    public List<(string name, decimal[] sale, decimal[] profit)> Rows { get; set; } = new();
    public string ChartJson { get; set; } = "{}";
    public async Task<IActionResult> OnGetAsync(string? sort_mode)
    {
        if (!await RestrictAsync(r)) return Denied();
        SortMode = sort_mode;
        (Months, Rows) = await r.MonthlyAsync(Clock.Today);
        if (sort_mode == "profit") Rows = Rows.OrderByDescending(x => x.profit.Sum()).ToList();
        var header = new List<object> { "Oy" };
        header.AddRange(Rows.Select(x => (object)x.name));
        var rows = Months.Select((m, i) =>
        {
            var row = new List<object> { m.ToString("MM.yyyy") };
            row.AddRange(Rows.Select(x => (object)(sort_mode == "profit" ? x.profit[i] : x.sale[i])));
            return row;
        }).ToList();
        ChartJson = System.Text.Json.JsonSerializer.Serialize(new { header, rows })
            .Replace("</", "<\\/"); // защита от </script>
        return Page();
    }
}
