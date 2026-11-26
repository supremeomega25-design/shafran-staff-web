using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// E'lon — редактирование бегущей строки (менеджер/админ)
public abstract class AnnouncementPage(AppDb db, UserCtx u, string scope) : AppPage(db, u)
{
    public string Text { get; set; } = "";
    public string TextRu { get; set; } = "";
    public string TextUz { get; set; } = "";
    public int Id { get; set; } = 1;
    public DateTime? Updated { get; set; }
    public bool Saved { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!U.IsManager) return Denied();
        var a = await Db.Announcements.AsNoTracking().FirstOrDefaultAsync(x => x.Scope == scope);
        Text = a?.Text ?? ""; TextRu = a?.TextRu ?? ""; TextUz = a?.TextUz ?? ""; Updated = a?.UpdatedAt; Id = a?.Id ?? 1;
        return Page();
    }

    /// POST как в оригинале: {text_ru, text_uz, text_lat, id}; старое поле text тоже принимается
    public async Task<IActionResult> OnPostAsync(string? text_ru, string? text_uz, string? text_lat, string? text)
    {
        if (!U.IsManager) return Denied();
        var a = await Db.Announcements.FirstOrDefaultAsync(x => x.Scope == scope);
        if (a == null) Db.Announcements.Add(a = new Announcement { Scope = scope });
        a.Text = (text_lat ?? text)?.Trim() ?? "";
        a.TextRu = text_ru?.Trim(); a.TextUz = text_uz?.Trim();
        a.UpdatedAt = Clock.Now;
        await Db.SaveChangesAsync();
        Text = a.Text; TextRu = a.TextRu ?? ""; TextUz = a.TextUz ?? ""; Updated = a.UpdatedAt; Id = a.Id; Saved = true;
        return Page();
    }
}

public class LineEditModel(AppDb db, UserCtx u) : AnnouncementPage(db, u, "doska");
public class ClientLineEditModel(AppDb db, UserCtx u) : AnnouncementPage(db, u, "client");
