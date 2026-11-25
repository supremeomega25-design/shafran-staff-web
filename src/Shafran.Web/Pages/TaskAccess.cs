using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

public static class TaskAccess
{
    /// Доступ к задаче: участник (автор/исполнитель/аудитор/заявитель) или менеджер/админ
    public static async Task<DoskaTask?> GetVisibleAsync(AppDb db, UserCtx u, int id)
    {
        var t = await db.Tasks.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null);
        if (t == null || u.Me == null) return null;
        var me = u.Me.Id;
        return u.IsManager || t.AuthorId == me || t.PerformerId == me || t.AuditorId == me || t.RequesterId == me ? t : null;
    }
}
