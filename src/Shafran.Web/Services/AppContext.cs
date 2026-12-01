using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;

namespace Shafran.Web.Services;

public static class Clock
{
    static readonly TimeZoneInfo Tz = FindTz();
    static TimeZoneInfo FindTz()
    {
        foreach (var id in new[] { "Asia/Tashkent", "West Asia Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
        return TimeZoneInfo.CreateCustomTimeZone("UZT", TimeSpan.FromHours(5), "UZT", "UZT");
    }
    /// Текущее время Ташкента (хранится в БД как timestamp without time zone)
    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Tz);
    public static DateOnly Today => DateOnly.FromDateTime(Now);
}

/// Текущий пользователь и язык на время запроса. Заполняется в middleware.
public class UserCtx
{
    public Staff? Me { get; set; }
    public int Lang { get; set; } = 3;
    public string T(string uz) => Services.Lang.T(Lang, uz);
    /// Уровень как в оригинале: меньше число — больше прав
    public int Level => Me == null ? 99 : (int)Me.Access;
    /// 1–2: учредитель, директор / IT — Admin-меню, пользователи, филиалы
    public bool IsAdmin => Level <= 2;
    /// 1–3: + офис — видит все аптеки, решает заявки
    public bool IsManager => Level <= 3;
    /// 4: заведующий аптекой
    public bool IsHead => Level <= 4;
    /// Право загружать продажи (sales.php): уровень ≤ 2 или Extra = 66
    public bool CanUploadSales => IsAdmin || Me?.Extra == 66;
    /// Видимые филиалы: офис — все, аптека — только свой
    public int? OnlyBranchId => IsManager ? null : Me?.BranchId;
}

public static class UserCtxMiddleware
{
    public static IApplicationBuilder UseUserCtx(this IApplicationBuilder app) => app.Use(async (http, next) =>
    {
        var ctx = http.RequestServices.GetRequiredService<UserCtx>();
        // ?lang=1|2|3 запоминается в cookie, как на оригинале
        if (int.TryParse(http.Request.Query["lang"], out var ql) && ql is >= 1 and <= 3)
        {
            ctx.Lang = ql;
            http.Response.Cookies.Append(Lang.Cookie, ql.ToString(), new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), HttpOnly = true });
        }
        else if (int.TryParse(http.Request.Cookies[Lang.Cookie], out var cl) && cl is >= 1 and <= 3)
            ctx.Lang = cl;

        if (http.User.Identity?.IsAuthenticated == true &&
            int.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid))
        {
            var db = http.RequestServices.GetRequiredService<AppDb>();
            ctx.Me = await db.Staff.AsNoTracking().FirstOrDefaultAsync(x => x.Id == uid && x.IsActive);
            // пароль сменили после входа (или cookie выдана до этой проверки) — вход недействителен
            if (ctx.Me != null && http.User.FindFirstValue(Pages.LoginModel.PwStampClaim) != Pages.LoginModel.PwStamp(ctx.Me.PasswordHash))
                ctx.Me = null;
            if (ctx.Me == null)
            {
                await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.SignOutAsync(http);
                http.Response.Redirect("/login.php");
                return;
            }
        }
        await next();
    });
}

/// Базовый класс страниц: БД, текущий пользователь, перевод.
public abstract class AppPage(AppDb db, UserCtx u) : PageModel
{
    protected AppDb Db { get; } = db;
    public UserCtx U { get; } = u;
    public Staff Me => U.Me!;
    public string T(string s) => U.T(s);

    protected IActionResult Denied() => new ContentResult
    {
        Content = $"<html><body><p>{System.Net.WebUtility.HtmlEncode(T("Ruxsat yo'q"))}</p><a href=\"/index.php\">Doska</a></body></html>",
        ContentType = "text/html; charset=utf-8",
        StatusCode = 403
    };
}
