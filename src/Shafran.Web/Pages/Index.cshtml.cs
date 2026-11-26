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
    /// Старая cookie фильтра (раньше фильтр запоминался). Оригинал фильтр НЕ запоминает — cookie только удаляем.
    public const string FilterCookie = "doska_filtr";

    [BindProperty(SupportsGet = true, Name = "mode")] public int Mode { get; set; }
    [BindProperty(SupportsGet = true, Name = "cat")] public int Cat { get; set; }
    /// mode=1&zaversh=1 — «Ijrochi tomonidan yakunlangan»: исполнитель выполнил, задача ещё не закрыта
    [BindProperty(SupportsGet = true, Name = "zaversh")] public int Zaversh { get; set; }
    [BindProperty(SupportsGet = true, Name = "project_id")] public int? ProjectId { get; set; }
    [BindProperty(SupportsGet = true, Name = "stat_author")] public int? StatAuthor { get; set; }
    [BindProperty(SupportsGet = true, Name = "stat_perfomer")] public int? StatPerformer { get; set; }
    [BindProperty(SupportsGet = true, Name = "stat_perfomer_ready")] public int? StatPerformerReady { get; set; }
    [BindProperty(SupportsGet = true, Name = "stat_perfomer_noready")] public int? StatPerformerNoReady { get; set; }
    [BindProperty(SupportsGet = true, Name = "stat_perfomer_finish")] public int? StatPerformerFinish { get; set; }
    [BindProperty(SupportsGet = true, Name = "stat_active_task")] public int? StatActive { get; set; }
    [BindProperty(SupportsGet = true, Name = "finished")] public int? StatFinished { get; set; }
    [BindProperty(SupportsGet = true, Name = "deadline")] public int? StatDeadline { get; set; }
    /// переход со stat.php: показываются задачи всех статусов по условию ссылки (режим доски не ограничивает)
    bool FromStat => StatAuthor != null || StatPerformer != null || StatPerformerReady != null || StatPerformerNoReady != null
        || StatPerformerFinish != null || StatActive != null || StatFinished != null || StatDeadline != null;

    /// null = VSE (все)
    public int? FiltrId { get; set; }
    public List<Staff> StaffList { get; set; } = new();
    public List<DoskaTask> Tasks { get; set; } = new();
    public string? Announcement { get; set; }
    public string? ProjectName { get; set; }

    public async Task<IActionResult> OnGetAsync(string? conf, int? id, int? pre_id)
    {
        // ссылки карточки как в оригинале: index.php?conf=adm_done (Bajarildi) / adm_cancel (O'chirish) &id=&pre_id=
        if ((conf == "adm_done" || conf == "adm_cancel") && id is int tid)
        {
            var t = await Find(tid);
            if (t != null && CanControl(t))
            {
                if (conf == "adm_done")
                {
                    if (t.AuthorId == Me.Id) t.AuthorConfirmedAt ??= Clock.Now;
                    if (t.AuditorId == Me.Id || U.IsAdmin) t.AuditedAt ??= Clock.Now;
                    t.ClosedAt ??= Clock.Now;
                }
                else
                {
                    t.DeletedAt = Clock.Now; t.DeletedById = Me.Id;
                    if (t.ZayavkaId is int zid && await Db.Zayavkas.FindAsync(zid) is { } z && z.TaskId == t.Id) { z.Status = 0; z.TaskId = null; }
                }
                await Db.SaveChangesAsync();
            }
            else if (t != null) return Denied();
            // назад к предыдущей карточке (pre_id), режим и категория сохраняются
            return Redirect(BackUrl(pre_id is > 0 ? pre_id : null));
        }
        // как в оригинале: фильтр действует только в ответе на «Filtrlash» (у нас — POST → GET с ?filtr_id=)
        if (Request.Cookies.ContainsKey(FilterCookie)) Response.Cookies.Delete(FilterCookie);
        FiltrId = StaffFilter.ParseStaff(Request.Query["filtr_id"]);
        await LoadAsync();
        return Page();
    }

    /// POST index.php {filtr_id} — фильтр по исполнителю (Ijrochi), 0 = BARCHASI. Не запоминается, как в оригинале.
    public IActionResult OnPost(string? filtr_id)
    {
        var back = BackUrl();
        return StaffFilter.ParseStaff(filtr_id) is int fid ? Redirect(back + (back.Contains('?') ? "&" : "?") + "filtr_id=" + fid) : Redirect(back);
    }

    async Task LoadAsync()
    {
        StaffList = await FilterLists.StaffAsync(Db, U);
        Announcement = (await Db.Announcements.AsNoTracking().FirstOrDefaultAsync(x => x.Scope == "doska"))?.For(U.Lang);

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
        if (!FromStat) q = Mode switch
        {
            1 when Zaversh == 1 => q.Where(x => x.ClosedAt == null && x.DoneAt != null),
            2 => q.Where(x => x.ClosedAt == null && x.ReadAt == null),
            3 => q.Where(x => x.ClosedAt != null),
            4 => q.Where(x => x.ClosedAt == null && x.Deadline < today),
            5 => q,   // mode=5&project_id= — все задачи проекта (ссылка из project.php)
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
        // те же условия, что в колонках stat.php
        if (StatPerformerReady is int sr) q = q.Where(x => x.PerformerId == sr && x.ReadAt != null && x.DoneAt == null);
        if (StatPerformerNoReady is int sn) q = q.Where(x => x.PerformerId == sn && x.ReadAt == null && x.DoneAt == null);
        if (StatPerformerFinish is int sf) q = q.Where(x => x.PerformerId == sf && x.DoneAt != null);
        if (StatActive is int sa2) q = q.Where(x => x.PerformerId == sa2 && x.ClosedAt == null);
        if (StatFinished is int sc) q = q.Where(x => x.PerformerId == sc && x.ClosedAt != null);
        if (StatDeadline is int sd) q = q.Where(x => x.PerformerId == sd && x.ClosedAt == null && x.Deadline < today);

        if (FiltrId is int fi)
            q = q.Where(x => x.PerformerId == fi);   // оригинал фильтрует по исполнителю (Ijrochi)

        // как в оригинале: «Yakunlangan» — последние 30 завершённых
        Tasks = await q.OrderByDescending(x => x.Id).Take(Mode == 3 ? 30 : 5000).ToListAsync();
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
        // Bajarildi: задача закрывается (уходит в «Yakunlangan»); галочки TASDIQLANDI — у того, кто подтвердил
        if (t.AuthorId == Me.Id) t.AuthorConfirmedAt ??= Clock.Now;
        if (t.AuditorId == Me.Id || U.IsAdmin) t.AuditedAt ??= Clock.Now;
        t.ClosedAt = Clock.Now;
        await Db.SaveChangesAsync();
        return Redirect(BackUrl(id));
    }

    /// Qabul qildim — заявитель (заведующий аптеки) принял выполненную работу
    public async Task<IActionResult> OnPostAcceptAsync(int id)
    {
        var t = await Find(id);
        if (t == null) return NotFound();
        if (t.RequesterId != Me.Id && !U.IsAdmin) return Denied();
        t.AcceptedAt ??= Clock.Now;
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
        if (Request.Query["zaversh"].ToString() is { Length: > 0 } zv) parts.Add("zaversh=" + Uri.EscapeDataString(zv));
        if (cat.Length > 0) parts.Add("cat=" + Uri.EscapeDataString(cat));
        foreach (var k in new[] { "project_id", "stat_author", "stat_perfomer", "stat_perfomer_ready", "stat_perfomer_noready", "stat_perfomer_finish", "stat_active_task", "finished", "deadline" })
            if (Request.Query[k].ToString() is { Length: > 0 } v) parts.Add(k + "=" + Uri.EscapeDataString(v));
        return "/index.php" + (parts.Count > 0 ? "?" + string.Join("&", parts) : "") + (anchor != null ? "#" + anchor : "");
    }

    /// Ссылка на вкладку категории с сохранением режима
    public string CatUrl(int cat) => $"/index.php?cat={cat}&mode={Mode}";
}
