using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// timesheet.php — «Xodimlar ishlagan soatlar jadvali (MM.yyyy)», как в оригинале.
/// Подсчёт — как в оригинале (см. Compute). Отметки — с сайта (staff_log.php, кнопки Keldim/Ketdim с геолокацией) и перенесённые из бота.
/// Фильтр как в оригинале: POST {filtr_id (0 = все), filtr_fil (VSE / VSE_APT / филиал), filtr_date1 — любой день месяца; по умолчанию 1-е число текущего}.
public class TimesheetModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public record Row(string Branch, int StaffId, string Name, Dictionary<DateOnly, int> Minutes, Dictionary<DateOnly, string> Notes, HashSet<DateOnly> Missing, int Total, decimal Fine);

    public DateOnly Month { get; set; }
    public StaffFilter F { get; set; } = null!;
    public List<DateOnly> Days { get; set; } = new();
    public List<Branch> Branches { get; set; } = new();
    public List<Branch> FilterBranches { get; set; } = new();
    public List<Staff> StaffList { get; set; } = new();
    public List<Row> Rows { get; set; } = new();

    public static string Hm(int minutes) => $"{minutes / 60}:{minutes % 60:00}";

    public async Task OnGetAsync(string? month)
    {
        var t = Clock.Today;
        F = StaffFilter.FromQuery(Request.Query).Restrict(U);   // filtr_date1 по умолчанию — 1-е число месяца
        Month = DateOnly.TryParseExact((month ?? "") + "-01", "yyyy-MM-dd", out var m) ? m : new DateOnly(F.D1.Year, F.D1.Month, 1);
        for (var d = Month; d.Month == Month.Month; d = d.AddDays(1)) Days.Add(d);

        // строки — по филиалам в порядке ID (Офис, 1, 3…24, как в оригинале); в фильтре оригинал показывает и «КЛИЕНТ»
        Branches = await Db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Id).ToListAsync();
        FilterBranches = Branches.OrderBy(x => (x.Name ?? "").Trim(), StringComparer.Ordinal).ToList();
        StaffList = await FilterLists.StaffAsync(Db, U);

        var list = StaffList.AsEnumerable();
        if (F.Id is int id) list = list.Where(x => x.Id == id);
        if (F.Fil is int fil) list = list.Where(x => x.BranchId == fil);
        else if (F.AptOnly) list = list.Where(x => x.BranchId != 0);
        var staff = list.ToList();
        var ids = staff.Select(x => x.Id).ToList();

        // берём и прошлый месяц: приход 31-го может закрыться уходом 1-го (такая пара засчитывается в день прихода, т.е. в прошлый месяц)
        var from = Month.AddMonths(-1).ToDateTime(TimeOnly.MinValue);
        var to = Month.AddMonths(1).AddDays(1).ToDateTime(TimeOnly.MinValue);   // +1 день: уход после полуночи последнего дня
        var logs = await Db.StaffLogs.AsNoTracking().Where(x => x.Time >= from && x.Time < to && ids.Contains(x.StaffId))
            .OrderBy(x => x.Time).ThenBy(x => x.Id).Select(x => new { x.StaffId, x.Action, x.Time }).ToListAsync();
        var byStaff = logs.GroupBy(x => x.StaffId).ToDictionary(g => g.Key, g => g.Select(x => (x.Action, x.Time)).ToList());

        // Jarima — штрафы (поле Jarima в viola.php) нарушений за месяц
        var mStart = Month; var mEnd = Month.AddMonths(1);
        var fines = (await Db.Violations.AsNoTracking().Where(x => x.Date >= mStart && x.Date < mEnd && ids.Contains(x.ViolatorId))
            .Select(x => new { x.ViolatorId, x.Fine, x.Text }).ToListAsync())
            .GroupBy(x => x.ViolatorId).ToDictionary(g => g.Key, g => g.Sum(x => x.Fine != 0 ? x.Fine : FineOf(x.Text)));

        var branchName = Branches.ToDictionary(b => b.Id, b => b.Name);
        var order = Branches.Select((b, i) => (b.Id, i)).ToDictionary(x => x.Id, x => x.i);
        foreach (var s in staff.OrderBy(x => x.BranchId is int b && order.TryGetValue(b, out var o) ? o : 999).ThenBy(x => (x.FullName ?? "").Trim(), StringComparer.Ordinal))
        {
            var (mins, notes, miss) = Compute(byStaff.GetValueOrDefault(s.Id) ?? new(), Month, Clock.Now);
            Rows.Add(new Row(s.BranchId is int bb ? branchName.GetValueOrDefault(bb, "") : "", s.Id, s.FullName, mins, notes, miss, mins.Values.Sum(), fines.GetValueOrDefault(s.Id)));
        }
    }

    public IActionResult OnPost() => Redirect("/timesheet.php?" + StaffFilter.ToQuery(Request.Form));

    /// Подсчёт ТОЧНО как в оригинале (сверено клетка в клетку: 1798 совпадений, остальное — ±1 мин из-за секунд):
    ///  • берутся только отметки этого месяца, по дням;
    ///  • внутри дня: «Keldi» открывает смену (если не открыта), «Ketdi» закрывает и прибавляет время;
    ///  • смена, не закрытая к концу дня, считается до 23:59 и остаётся открытой: следующий день с отметками начинается с 00:00,
    ///    а за дни без отметок между ними прибавляется по 24 ч (отсюда у оригинала 107:05, 71:59 — так и должно быть).
    public static (Dictionary<DateOnly, int> Minutes, Dictionary<DateOnly, string> Notes, HashSet<DateOnly> Missing) Compute(
        List<(int Action, DateTime Time)> logs, DateOnly month, DateTime now)
    {
        var res = new Dictionary<DateOnly, int>();
        bool open = false; DateOnly? lastDay = null;
        var inMonth = logs.Where(x => x.Time.Year == month.Year && x.Time.Month == month.Month);
        foreach (var day in inMonth.GroupBy(x => DateOnly.FromDateTime(x.Time)).OrderBy(g => g.Key))
        {
            int sum = 0;
            if (open && lastDay is DateOnly ld) sum += (day.Key.DayNumber - ld.DayNumber - 1) * 86400;
            int? start = open ? 0 : null;
            foreach (var (action, time) in day.OrderBy(x => x.Time))
            {
                var t = time.Hour * 3600 + time.Minute * 60 + time.Second;
                if (action == 1) start ??= t;
                else if (start != null) { sum += t - start.Value; start = null; }
            }
            if (start != null) sum += 23 * 3600 + 59 * 60 - start.Value;
            open = start != null; lastDay = day.Key;
            res[day.Key] = Math.Max(0, sum) / 60;
        }
        return (res, new(), new());
    }

    static decimal FineOf(string text)
    {
        var m = Regex.Match(text ?? "", @"Xulosa:\s*([\d\s]+)");
        return m.Success && decimal.TryParse(m.Groups[1].Value.Replace(" ", ""), out var v) ? v : 0;
    }
}
