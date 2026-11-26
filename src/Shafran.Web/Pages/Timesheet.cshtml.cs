using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// timesheet.php — «Xodimlar ishlagan soatlar jadvali (MM.yyyy)», как в оригинале.
/// Подсчёт — по парам «Keldi → Ketdi» (см. Compute). Отметки — с сайта (staff_log.php, кнопки Keldim/Ketdim с геолокацией) и перенесённые из бота.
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

    /// Предел смены — 26 ч: в аптеках бывают суточные дежурства (08:00 → 08:00) и смены через полночь.
    /// Пара «Keldi → Ketdi» длиннее — значит, сотрудник забыл отметить «Ketdi» (у старого сайта из-за этого 107:05, 71:59, 47:59).
    public const double MaxShiftHours = 26;

    /// Отработанное время по дням месяца — по парам «Keldi → Ketdi», как в оригинале:
    ///  • смена через полночь делится по дням: до 23:59 — в день прихода, с 00:00 — в следующий день
    ///    (как в оригинале: 09:19 → 11:00 следующего дня = 14:40 + 11:00; полные сутки = 23:59);
    ///  • «Keldi» без «Ketdi» (или пара длиннее MaxShiftHours) — время не засчитывается, день помечается «Ketdi yo'q»
    ///    (оригинал в этом случае считает до следующей отметки через несколько суток — отсюда 71:59, 107:05);
    ///  • повторный «Keldi» при открытой смене — предыдущий приход остаётся без ухода; «Ketdi» без прихода — пропускается;
    ///  • сегодняшняя открытая смена (сотрудник сейчас на работе) не считается, как в оригинале, — только подсказка «hozir ishda».
    /// Notes[день] — пояснение для подсказки: «08:05–23:25», «00:00–09:20», «Keldi 10:35, Ketdi yo'q», «Keldi 08:00 — hozir ishda».
    public static (Dictionary<DateOnly, int> Minutes, Dictionary<DateOnly, string> Notes, HashSet<DateOnly> Missing) Compute(
        List<(int Action, DateTime Time)> logs, DateOnly month, DateTime now, double maxHours = MaxShiftHours)
    {
        var sec = new Dictionary<DateOnly, int>();
        var notes = new Dictionary<DateOnly, string>();
        var missing = new HashSet<DateOnly>();
        void Note(DateOnly d, string n) => notes[d] = notes.TryGetValue(d, out var old) ? old + "; " + n : n;
        void Pair(DateTime from, DateTime to)
        {
            var s = from;
            while (true)
            {
                var d = DateOnly.FromDateTime(s);
                var next = d.AddDays(1).ToDateTime(TimeOnly.MinValue);
                var last = to < next;                                    // уход в этот же день
                var e = last ? to : d.ToDateTime(new TimeOnly(23, 59));  // иначе — до 23:59, как в оригинале
                if (e < s) e = s;
                sec[d] = sec.GetValueOrDefault(d) + (int)(e - s).TotalSeconds;
                Note(d, $"{s:HH:mm}–{(last ? to.ToString("HH:mm") : "24:00")}");
                if (last) break;
                s = next;
                if (s >= to) break;                                      // ушёл ровно в 00:00
            }
        }
        void Miss(DateTime from)
        {
            var d = DateOnly.FromDateTime(from);
            sec.TryAdd(d, 0); missing.Add(d);
            Note(d, $"Keldi {from:HH:mm}, Ketdi yo'q");
        }
        var max = TimeSpan.FromHours(maxHours);
        DateTime? start = null;
        foreach (var (action, time) in logs.OrderBy(x => x.Time))
        {
            if (action == 1)
            {
                if (start is DateTime st) Miss(st);
                start = time;
            }
            else if (start is DateTime st)
            {
                if (time - st <= max) Pair(st, time); else Miss(st);
                start = null;
            }
        }
        if (start is DateTime open)
        {
            if (now >= open && now - open <= max) Note(DateOnly.FromDateTime(open), $"Keldi {open:HH:mm} — hozir ishda");
            else Miss(open);
        }
        bool InMonth(DateOnly d) => d.Year == month.Year && d.Month == month.Month;
        return (sec.Where(x => InMonth(x.Key)).ToDictionary(x => x.Key, x => x.Value / 60),
                notes.Where(x => InMonth(x.Key)).ToDictionary(x => x.Key, x => x.Value),
                missing.Where(InMonth).ToHashSet());
    }

    static decimal FineOf(string text)
    {
        var m = Regex.Match(text ?? "", @"Jarima:\s*(\d[\d ]*)");
        if (!m.Success) m = Regex.Match(text ?? "", @"Xulosa:\s*(\d[\d ]*)");
        return m.Success && decimal.TryParse(m.Groups[1].Value.Replace(" ", ""), out var v) ? v : 0;
    }
}
