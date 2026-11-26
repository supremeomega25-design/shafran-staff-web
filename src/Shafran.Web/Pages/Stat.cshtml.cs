using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// stat.php?fil= — статистика задач, как в оригинале:
/// fil=1 (по умолчанию) — сотрудники офиса, fil=2 — аптек, fil=3 — все.
/// Итоги: Bajarilgan (закрытые), Bajarilmoqda (активные). По сотруднику (все задачи, кроме удалённых):
/// Muallif — автор; Ijrochi — исполнитель; uqidi — прочитал, не выполнил; uqimadi — не прочитал; bajardi — выполнил;
/// Faol — не закрыты; Yopildi — закрыты; Muddati o'tgan — не закрыты и срок прошёл. Нули не показываются.
public class StatModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public record Row(int Id, string Name, int Author, int Performer, int Read, int NotRead, int Done, int Active, int Closed, int Overdue);

    public int Fil { get; set; } = 1;
    public int TotalClosed { get; set; }
    public int TotalActive { get; set; }
    public List<Row> Rows { get; set; } = new();

    public async Task OnGetAsync(int? fil)
    {
        Fil = fil is 2 or 3 ? fil.Value : 1;
        var sq = Db.Staff.AsNoTracking().Where(x => x.IsActive && x.Id != 0 && x.Access != AccessLevel.Mijoz);
        if (Fil == 1) sq = sq.Where(x => x.BranchId == 0);
        else if (Fil == 2) sq = sq.Where(x => x.BranchId != 0);
        if (!U.IsManager) { var me = Me.Id; sq = sq.Where(x => x.Id == me); }
        var staff = await sq.OrderBy(x => x.Id).Select(x => new { x.Id, x.FullName }).ToListAsync();
        var ids = staff.Select(x => x.Id).ToList();
        var today = Clock.Today;

        var all = Db.Tasks.AsNoTracking().Where(x => x.DeletedAt == null);
        TotalClosed = await all.CountAsync(x => x.ClosedAt != null);
        TotalActive = await all.CountAsync(x => x.ClosedAt == null);

        var tasks = await all.Where(x => ids.Contains(x.PerformerId) || ids.Contains(x.AuthorId))
            .Select(x => new { x.AuthorId, x.PerformerId, x.ReadAt, x.DoneAt, x.ClosedAt, x.Deadline })
            .ToListAsync();

        foreach (var s in staff)
        {
            var p = tasks.Where(t => t.PerformerId == s.Id).ToList();
            var r = new Row(s.Id, s.FullName,
                Author: tasks.Count(t => t.AuthorId == s.Id),
                Performer: p.Count,
                Read: p.Count(t => t.ReadAt != null && t.DoneAt == null),
                NotRead: p.Count(t => t.ReadAt == null && t.DoneAt == null),
                Done: p.Count(t => t.DoneAt != null),
                Active: p.Count(t => t.ClosedAt == null),
                Closed: p.Count(t => t.ClosedAt != null),
                Overdue: p.Count(t => t.ClosedAt == null && t.Deadline < today));
            if (r.Author + r.Performer > 0) Rows.Add(r);
        }
    }
}
