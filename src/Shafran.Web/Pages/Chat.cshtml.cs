using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// chat.php?id= — переписка по задаче. POST {text, author_id, doska_id}
public class ChatModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public DoskaTask Item { get; set; } = null!;
    public List<TaskMessage> Messages { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var t = await TaskAccess.GetVisibleAsync(Db, U, id);
        if (t == null) return Denied();
        Item = t;
        Messages = await Db.TaskMessages.AsNoTracking().Include(x => x.Author)
            .Where(x => x.TaskId == id).OrderBy(x => x.Id).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? text, int doska_id)
    {
        var t = await TaskAccess.GetVisibleAsync(Db, U, doska_id);
        if (t == null) return Denied();
        if (!string.IsNullOrWhiteSpace(text))
        {
            // автор берётся из сессии, а не из hidden-поля author_id
            Db.TaskMessages.Add(new TaskMessage { TaskId = t.Id, AuthorId = Me.Id, Text = text.Trim(), CreatedAt = Clock.Now });
            await Db.SaveChangesAsync();
        }
        return Redirect("/chat.php?id=" + t.Id);
    }
}
