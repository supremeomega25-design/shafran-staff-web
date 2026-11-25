using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// E'lon — редактирование бегущей строки (менеджер/админ)
public abstract class AnnouncementPage(AppDb db, UserCtx u, string scope) : AppPage(db, u)
{
    public string Text { get; set; } = "";
    public DateTime? Updated { get; set; }
    public bool Saved { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!U.IsManager) return Denied();
        var a = await Db.Announcements.AsNoTracking().FirstOrDefaultAsync(x => x.Scope == scope);
        Text = a?.Text ?? ""; Updated = a?.UpdatedAt;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? text)
    {
        if (!U.IsManager) return Denied();
        var a = await Db.Announcements.FirstOrDefaultAsync(x => x.Scope == scope);
        if (a == null) Db.Announcements.Add(a = new Announcement { Scope = scope });
        a.Text = text?.Trim() ?? "";
        a.UpdatedAt = Clock.Now;
        await Db.SaveChangesAsync();
        Text = a.Text; Updated = a.UpdatedAt; Saved = true;
        return Page();
    }
}

public class LineEditModel(AppDb db, UserCtx u) : AnnouncementPage(db, u, "doska");
public class ClientLineEditModel(AppDb db, UserCtx u) : AnnouncementPage(db, u, "client");
