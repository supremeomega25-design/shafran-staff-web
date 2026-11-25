using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// index.php — Doska (доска задач).
/// mode: 0 активные, 2 не подтверждено исполнителем, 3 завершённые, 4 просроченные
/// cat: 0 все, 1 офис, 2 аптека
/// stat_author / stat_perfomer / stat_perfomer_ready / stat_perfomer_noready — переходы со stat.php
public class IndexModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    /// Новое имя: старая cookie "filtr_id" со значением 0 (раньше = «все») теперь означала бы admin (ID 0)
    public const string FilterCookie = "doska_filtr";

    [BindProperty(SupportsGet = true, Name = "mode")] public int Mode { get; set; }
    [BindProperty(SupportsGet = true, Name = "cat")] public int Cat { get; set; }
    [BindProperty(SupportsGet = true, Name = "project_id")] public int? ProjectId { get; set; }
    [BindProperty(SupportsGet = true, Name = "stat_author")] public int? StatAuthor { get; set; }
    [BindProperty(SupportsGet = true, Name = "stat_perfomer")] public int? StatPerformer { get; set; }
    [BindProperty(SupportsGet = true, Name = "stat_perfomer_ready")] public int? StatPerformerReady { get; set; }
    [BindProperty(SupportsGet = true, Name = "stat_perfomer_noready")] public int? StatPerformerNoReady { get; set; }

    /// null = VSE (все)
    public int? FiltrId { get; set; }
    public List<Staff> StaffList { get; set; } = new();
    public List<DoskaTask> Tasks { get; set; } = new();
    public string? Announcement { get; set; }
    public string? ProjectName { get; set; }

    public async Task OnGetAsync()
    {
        FiltrId = int.TryParse(Request.Cookies[FilterCookie], out var f) ? f : null;
        await LoadAsync();
    }

    /// POST index.php {filtr_id} — фильтр по сотруднику (запоминается)
    public async Task<IActionResult> OnPostAsync(string? filtr_id)
    {
        await Task.CompletedTask;
        if (int.TryParse(filtr_id, out var fid))
            Response.Cookies.Append(FilterCookie, fid.ToString(), new CookieOptions { HttpOnly = true, Expires = DateTimeOffset.UtcNow.AddDays(30) });
        else Response.Cookies.Delete(FilterCookie);
        return Redirect(BackUrl());
    }

    async Task LoadAsync()
    {
        StaffList = await Db.Staff.AsNoTracking().Where(x => x.IsActive && x.Access != AccessLevel.Mijoz).OrderBy(x => x.FullName).ToListAsync();
        Announcement = await Db.Announcements.Where(x => x.Scope == "doska").Select(x => x.Text).FirstOrDefaultAsync();

        var q = Db.Tasks.AsNoTracking()
            .Include(x => x.Author).Include(x => x.Performer).Include(x => x.Auditor).Include(x => x.Requester)
            .Include(x => x.Branch).Include(x => x.Files)
            .Where(x => x.DeletedAt == null);

        // обычный сотрудник видит только свои задачи
        if (!U.IsManager)
        {
            var id = Me.Id;
            q = q.Where(x => x.AuthorId == id || x.PerformerId == id || x.AuditorId == id || x.RequesterId == id);
        }

        var today = Clock.Today;
        q = Mode switch
        {
            2 => q.Where(x => x.ClosedAt == null && x.ReadAt == null),
            3 => q.Where(x => x.ClosedAt != null),
            4 => q.Where(x => x.ClosedAt == null && x.Deadline < today),
            _ => q.Where(x => x.ClosedAt == null)
        };

        if (Cat is 1 or 2) q = q.Where(x => x.Category == (TaskCategory)Cat);
        if (ProjectId is int pid)
        {
            q = q.Where(x => x.ProjectId == pid);
            ProjectName = await Db.Projects.Where(x => x.Id == pid).Select(x => x.Name).FirstOrDefaultAsync();
        }
        if (StatAuthor is int sa) q = q.Where(x => x.AuthorId == sa);
        if (StatPerformer is int sp) q = q.Where(x => x.PerformerId == sp);
        if (StatPerformerReady is int sr) q = q.Where(x => x.PerformerId == sr && x.DoneAt != null);
        if (StatPerformerNoReady is int sn) q = q.Where(x => x.PerformerId == sn && x.ReadAt == null);

        if (FiltrId is int fi)
            q = q.Where(x => x.PerformerId == fi || x.AuthorId == fi || x.AuditorId == fi);

        Tasks = await q.OrderByDescending(x => x.Id).Take(Mode == 3 ? 1000 : 5000).ToListAsync();
    }

    // ---------- действия по задаче ----------

    async Task<DoskaTask?> Find(int id) => await Db.Tasks.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null);

    bool CanControl(DoskaTask t) => U.IsAdmin || t.AuthorId == Me.Id || t.AuditorId == Me.Id;

    /// Uqidim — исполнитель прочитал / принял задачу
    public async Task<IActionResult> OnPostReadAsync(int id)
    {
        var t = await Find(id);
        if (t == null) return NotFound();
        if (t.PerformerId != Me.Id && !U.IsAdmin) return Denied();
        t.ReadAt ??= Clock.Now;
        await Db.SaveChangesAsync();
        return Redirect(BackUrl(id));
    }

    /// Bajardim — исполнитель выполнил
    public async Task<IActionResult> OnPostDoneAsync(int id)
    {
        var t = await Find(id);
        if (t == null) return NotFound();
        if (t.PerformerId != Me.Id && !U.IsAdmin) return Denied();
        t.ReadAt ??= Clock.Now;
        t.DoneAt = Clock.Now;
        await Db.SaveChangesAsync();
        return Redirect(BackUrl(id));
    }

    /// TASDIQLANDI — автор/аудитор подтверждает, задача закрывается
    public async Task<IActionResult> OnPostConfirmAsync(int id)
    {
        var t = await Find(id);
        if (t == null) return NotFound();
        if (!CanControl(t)) return Denied();
        t.DoneAt ??= Clock.Now;
        t.ClosedAt = Clock.Now;
        await Db.SaveChangesAsync();
        return Redirect(BackUrl(id));
    }

    /// Qaytarish — вернуть исполнителю (снять «выполнено» / открыть закрытую)
    public async Task<IActionResult> OnPostReturnAsync(int id)
    {
        var t = await Find(id);
        if (t == null) return NotFound();
        if (!CanControl(t)) return Denied();
        t.DoneAt = null;
        t.ClosedAt = null;
        await Db.SaveChangesAsync();
        return Redirect(BackUrl(id));
    }

    /// O'chirish (adm_cancel) — задача удаляется (автор, аудитор или уровень ≤ 2), заявка снова становится новой
    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var t = await Find(id);
        if (t == null) return NotFound();
        if (!CanControl(t)) return Denied();
        t.DeletedAt = Clock.Now; t.DeletedById = Me.Id;
        if (t.ZayavkaId is int zid && await Db.Zayavkas.FindAsync(zid) is { } z && z.TaskId == t.Id) { z.Status = 0; z.TaskId = null; }
        await Db.SaveChangesAsync();
        return Redirect(BackUrl());
    }

    /// Ustuvorlik — смена приоритета (автор/аудитор)
    public async Task<IActionResult> OnPostPriorityAsync(int id, int priority)
    {
        var t = await Find(id);
        if (t == null) return NotFound();
        if (!CanControl(t)) return Denied();
        t.Priority = Math.Clamp(priority, 1, 3);
        await Db.SaveChangesAsync();
        return Redirect(BackUrl(id));
    }

    string BackUrl(int? anchor = null)
    {
        var mode = Request.Query["mode"].ToString();
        var cat = Request.Query["cat"].ToString();
        var parts = new List<string>();
        if (mode.Length > 0) parts.Add("mode=" + Uri.EscapeDataString(mode));
        if (cat.Length > 0) parts.Add("cat=" + Uri.EscapeDataString(cat));
        foreach (var k in new[] { "project_id", "stat_author", "stat_perfomer", "stat_perfomer_ready", "stat_perfomer_noready" })
            if (Request.Query[k].ToString() is { Length: > 0 } v) parts.Add(k + "=" + Uri.EscapeDataString(v));
        return "/index.php" + (parts.Count > 0 ? "?" + string.Join("&", parts) : "") + (anchor != null ? "#t" + anchor : "");
    }

    /// Ссылка на вкладку категории с сохранением режима
    public string CatUrl(int cat) => $"/index.php?cat={cat}&mode={Mode}";
}
