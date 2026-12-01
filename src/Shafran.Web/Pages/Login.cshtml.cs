using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// Без проверки токена формы: страница входа могла быть открыта до перезапуска сайта (как у оригинала — без токенов)
[Microsoft.AspNetCore.Mvc.IgnoreAntiforgeryToken]
public class LoginModel(AppDb db, UserCtx u, ILogger<LoginModel> log) : AppPage(db, u)
{
    public string? LoginName { get; set; }
    public string? ReturnUrl { get; set; }
    public bool Error { get; set; }

    public void OnGet(string? returnUrl) => ReturnUrl = returnUrl;

    public async Task<IActionResult> OnPostAsync(string login, string password, string? returnUrl)
    {
        login = (login ?? "").Trim(); password ??= "";
        LoginName = login; ReturnUrl = returnUrl;
        var user = await Db.Staff.FirstOrDefaultAsync(x => x.Login == login && x.IsActive);
        if (user == null || new PasswordHasher<Staff>().VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed)
        {
            log.LogWarning("Вход: неудачно, login={Login}, {Reason}, ip={Ip}", login, user == null ? "пользователь не найден или отключён" : "неверный пароль", Services.InboxService.ClientIp(HttpContext));
            Error = true;
            return Page();
        }
        await SignInAsync(HttpContext, user);
        log.LogInformation("Вход: {Name} (id={Id}, доступ={Access})", user.FullName, user.Id, user.Access);
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/index.php");
    }

    /// Отпечаток пароля в cookie: после смены пароля старые входы (на других устройствах) перестают действовать
    public const string PwStampClaim = "pw";
    public static string PwStamp(string? hash) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(hash ?? "")))[..16];

    public static Task SignInAsync(HttpContext http, Staff user)
    {
        var id = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.FullName),
            new Claim(ClaimTypes.Role, user.Access.ToString()),
            new Claim(PwStampClaim, PwStamp(user.PasswordHash))
        }, CookieAuthenticationDefaults.AuthenticationScheme);
        return http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(id),
            new AuthenticationProperties { IsPersistent = true });
    }
}
