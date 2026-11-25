using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// Mijoz: как в оригинале доступ клиента = списки Mahsulotlar (good), Ishlab chiqaruvchilar (producer), Ta'minotchilar (org).
/// Менеджер выбирает клиента для просмотра (admin_view_client) — запоминается в cookie, как сессия оригинала.
public static class ClientCtx
{
    public const string Cookie = "admin_view_client";
    public static readonly string[] Types = { "good", "producer", "org" };

    /// Клиент, чьи данные показываются: сам пользователь или выбранный менеджером
    public static int? ViewedClient(HttpContext http, UserCtx u)
    {
        if (u.Me == null) return null;
        if (!u.IsManager) return u.Me.Id;
        return int.TryParse(http.Request.Cookies[Cookie], out var id) ? id : null;
    }

    public static void SetViewed(HttpContext http, string? value)
    {
        if (int.TryParse(value, out var id))
            http.Response.Cookies.Append(Cookie, id.ToString(), new CookieOptions { HttpOnly = true, Expires = DateTimeOffset.UtcNow.AddDays(7) });
        else http.Response.Cookies.Delete(Cookie);
    }

    /// Клиенты для выпадающего списка: у кого есть доступы или уровень Mijoz
    public static Task<List<Staff>> ClientsAsync(AppDb db) =>
        db.Staff.AsNoTracking()
            .Where(s => s.Access == AccessLevel.Mijoz || db.ClientAccess.Any(a => a.StaffId == s.Id && a.Type != "upload"))
            .OrderBy(s => s.FullName).ToListAsync();

    public static async Task<List<ClientAccess>> AccessAsync(AppDb db, int clientId) =>
        await db.ClientAccess.AsNoTracking().Where(x => x.StaffId == clientId && x.Type != "upload" && x.Code != null).ToListAsync();

    /// "344335 : НАЗВАНИЕ" — как выводит оригинал
    public static async Task<Dictionary<string, List<string>>> ListAsync(AppDb db, int clientId)
    {
        var acc = await AccessAsync(db, clientId);
        var goodCodes = acc.Where(a => a.Type == "good").Select(a => a.Code!).ToList();
        var prodCodes = acc.Where(a => a.Type == "producer").Select(a => a.Code!).ToList();
        var orgCodes = acc.Where(a => a.Type is "org" or "supplier").Select(a => a.Code!).ToList();
        var goods = await db.ImpGoods.AsNoTracking().Where(x => goodCodes.Contains(x.Code)).GroupBy(x => x.Code).Select(g => new { g.Key, N = g.Min(x => x.Name)! }).ToDictionaryAsync(x => x.Key, x => x.N);
        var prods = await db.ImpProducers.AsNoTracking().Where(x => prodCodes.Contains(x.Code)).GroupBy(x => x.Code).Select(g => new { g.Key, N = g.Min(x => x.Name)! }).ToDictionaryAsync(x => x.Key, x => x.N);
        var orgs = await db.ImpOrgs.AsNoTracking().Where(x => orgCodes.Contains(x.Code)).GroupBy(x => x.Code).Select(g => new { g.Key, N = g.Min(x => x.Name)! }).ToDictionaryAsync(x => x.Key, x => x.N);
        string L(string c, Dictionary<string, string> d) => c + " : " + (d.TryGetValue(c, out var n) ? n : "");
        return new()
        {
            ["good"] = goodCodes.Select(c => L(c, goods)).OrderBy(x => x[(x.IndexOf(':') + 1)..]).ToList(),
            ["producer"] = prodCodes.Select(c => L(c, prods)).OrderBy(x => x[(x.IndexOf(':') + 1)..]).ToList(),
            ["org"] = orgCodes.Select(c => L(c, orgs)).OrderBy(x => x[(x.IndexOf(':') + 1)..]).ToList(),
        };
    }
}
