using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// stat.php?fil= — статистика задач по сотрудникам
public class StatModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public record Row(int Id, string Name, int Author, int Performer, int Read, int NotRead, int Done, int Active, int Closed, int Overdue);

    public int? Fil { get; set; }
    public List<Branch> Branches { get; set; } = new();
    public List<Row> Rows { get; set; } = new();

    public async Task OnGetAsync(int? fil)
    {
        Fil = fil;
        Branches = await Db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).ToListAsync();
        var sq = Db.Staff.AsNoTracking().Where(x => x.IsActive && x.Access != AccessLevel.Mijoz);
        if (fil != null) sq = sq.Where(x => x.BranchId == fil);
        if (!U.IsManager) { var me = Me.Id; sq = sq.Where(x => x.Id == me); }
        var staff = await sq.OrderBy(x => x.FullName).Select(x => new { x.Id, x.FullName }).ToListAsync();
        var ids = staff.Select(x => x.Id).ToList();
        var today = Clock.Today;

        var tasks = await Db.Tasks.AsNoTracking()
            .Where(x => x.DeletedAt == null && (ids.Contains(x.PerformerId) || ids.Contains(x.AuthorId)))
            .Select(x => new { x.AuthorId, x.PerformerId, x.ReadAt, x.DoneAt, x.ClosedAt, x.Deadline })
            .ToListAsync();

        var active = tasks.Where(t => t.ClosedAt == null).ToList();
        Rows = staff.Select(s =>
        {
            var asPerf = active.Where(t => t.PerformerId == s.Id).ToList();
            return new Row(s.Id, s.FullName,
                Author: active.Count(t => t.AuthorId == s.Id),
                Performer: asPerf.Count,
                Read: asPerf.Count(t => t.ReadAt != null),
                NotRead: asPerf.Count(t => t.ReadAt == null),
                Done: asPerf.Count(t => t.DoneAt != null),
                Active: active.Count(t => t.PerformerId == s.Id || t.AuthorId == s.Id),
                Closed: tasks.Count(t => t.ClosedAt != null && t.PerformerId == s.Id),
                Overdue: asPerf.Count(t => t.Deadline < today));
        }).ToList();
    }
}
