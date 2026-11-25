using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// timesheet.php — табель за месяц.
/// Смена = «Keldi» → последний «Ketdi» до следующего «Keldi». Часы смены относятся к дню прихода,
/// поэтому смены через полночь (филиалы до 01:00 и круглосуточные) считаются правильно.
public class TimesheetModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    /// Hours — только закрытые смены; Open — дни, где есть «Keldi» без «Ketdi»
    public record Row(string Name, Dictionary<DateOnly, double> Hours, Dictionary<DateOnly, string> Span, HashSet<DateOnly> Open)
    {
        public int DaysWorked => Hours.Keys.Union(Open).Count();
        public double Total => Hours.Values.Sum();
    }

    /// Смена длиннее этого считается незакрытой (забыли нажать «Ketdi»)
    static readonly TimeSpan MaxShift = TimeSpan.FromHours(26);

    public DateOnly Month { get; set; }
    public int? Fil { get; set; }
    public List<DateOnly> Days { get; set; } = new();
    public List<Branch> Branches { get; set; } = new();
    public List<Row> Rows { get; set; } = new();

    public async Task OnGetAsync(string? month, int? fil)
    {
        var t = Clock.Today;
        Month = DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", out var m) ? m : new DateOnly(t.Year, t.Month, 1);
        Branches = await Db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).ToListAsync();
        for (var d = Month; d.Month == Month.Month; d = d.AddDays(1)) Days.Add(d);

        var from = Month.ToDateTime(TimeOnly.MinValue);
        var to = Month.AddMonths(1).ToDateTime(TimeOnly.MinValue);
        var sq = Db.Staff.AsNoTracking().Where(x => x.IsActive && x.Access != AccessLevel.Mijoz);
        if (U.Level == 4) fil = Me.BranchId ?? -1;               // заведующий — своя аптека
        if (U.Level >= 5) { var me = Me.Id; sq = sq.Where(x => x.Id == me); fil = null; } // помощник/фармацевт — только себя
        if (fil != null) sq = sq.Where(x => x.BranchId == fil);
        Fil = fil;
        var staff = await sq.OrderBy(x => x.FullName).Select(x => new { x.Id, x.FullName }).ToListAsync();
        var ids = staff.Select(x => x.Id).ToList();
        // берём запас по краям: «Ketdi» после полуночи последнего дня месяца закрывает смену этого месяца
        var qFrom = from - MaxShift; var qTo = to + MaxShift;
        var logs = await Db.StaffLogs.AsNoTracking().Where(x => x.Time >= qFrom && x.Time < qTo && ids.Contains(x.StaffId))
            .OrderBy(x => x.Time).Select(x => new { x.StaffId, x.Action, x.Time }).ToListAsync();
        var byStaff = logs.GroupBy(x => x.StaffId).ToDictionary(g => g.Key, g => g.Select(x => (x.Action, x.Time)).ToList());

        foreach (var s in staff)
        {
            var hours = new Dictionary<DateOnly, double>();
            var span = new Dictionary<DateOnly, string>();
            var open = new HashSet<DateOnly>();
            if (byStaff.TryGetValue(s.Id, out var list))
                foreach (var (inT, outT) in Shifts(list))
                {
                    var day = DateOnly.FromDateTime(inT);
                    if (day < Month || day >= Month.AddMonths(1)) continue;   // смена из соседнего месяца
                    var text = outT == null ? $"{inT:HH:mm}–?" : $"{inT:HH:mm}–{outT:HH:mm}";
                    span[day] = span.TryGetValue(day, out var prev) ? prev + ", " + text : text;
                    if (outT == null) open.Add(day);
                    else hours[day] = hours.GetValueOrDefault(day) + (outT.Value - inT).TotalHours;
                }
            Rows.Add(new Row(s.FullName, hours, span, open));
        }
    }

    /// Разбивает отметки (по времени) на смены: первый «Keldi» открывает смену, «Ketdi» закрывает
    /// (повторный «Ketdi» сдвигает конец), следующий «Keldi» после «Ketdi» — новая смена.
    static IEnumerable<(DateTime In, DateTime? Out)> Shifts(List<(int Action, DateTime Time)> list)
    {
        DateTime? inT = null, outT = null;
        foreach (var (action, time) in list)
        {
            if (action == 1)
            {
                if (inT != null && (outT != null || time - inT > MaxShift))
                {
                    yield return (inT.Value, outT);
                    inT = null; outT = null;
                }
                inT ??= time;                                     // повторный «Keldi» в открытой смене игнорируем
            }
            else if (action == 2 && inT != null && time - inT <= MaxShift)
                outT = time;                                      // «Ketdi» без «Keldi» или слишком поздний — игнорируем
        }
        if (inT != null) yield return (inT.Value, outT);
    }
}
