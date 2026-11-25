using Microsoft.AspNetCore.Mvc;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// fin_zayavka_new.php — POST {author_id, text, summa, deadline}
public class FinZayavkaNewModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(string? text, decimal summa, DateOnly deadline)
    {
        if (string.IsNullOrWhiteSpace(text)) return Redirect("/fin_zayavka_new.php");
        Db.FinRequests.Add(new FinRequest
        {
            AuthorId = Me.Id, // автор из сессии, author_id из формы игнорируется
            Text = text.Trim(),
            Amount = Math.Max(0, summa),
            Deadline = deadline == default ? Clock.Today : deadline,
            CreatedAt = Clock.Now
        });
        await Db.SaveChangesAsync();
        return Redirect("/fin_zayavka.php");
    }
}
