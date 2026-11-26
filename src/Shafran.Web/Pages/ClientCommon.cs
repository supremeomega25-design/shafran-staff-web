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
            .Where(s => s.Access == AccessLevel.Mijoz)   // как в оригинале: в списках только клиенты (179)
            .OrderBy(s => s.FullName).ToListAsync();

    public static async Task<List<ClientAccess>> AccessAsync(AppDb db, int clientId) =>
        await db.ClientAccess.AsNoTracking().Where(x => x.StaffId == clientId && x.Type != "upload" && x.Code != null).ToListAsync();

    /// Доступы всех клиентов сразу (client_list.php для менеджера): клиент → тип → строки «КОД : НАЗВАНИЕ»
    public static async Task<Dictionary<int, Dictionary<string, List<string>>>> ListAllAsync(AppDb db, IEnumerable<int> clientIds)
    {
        var ids = clientIds.ToList();
        var acc = await db.ClientAccess.AsNoTracking().Where(x => ids.Contains(x.StaffId) && x.Type != "upload" && x.Code != null).ToListAsync();
        var names = await NamesAsync(db, acc);
        return acc.GroupBy(a => a.StaffId).ToDictionary(g => g.Key, g => Format(g.ToList(), names));
    }

    /// "344335 : НАЗВАНИЕ" — как выводит оригинал
    public static async Task<Dictionary<string, List<string>>> ListAsync(AppDb db, int clientId)
    {
        var acc = await AccessAsync(db, clientId);
        return Format(acc, await NamesAsync(db, acc));
    }

    static string Kind(string type) => type is "org" or "supplier" ? "org" : type;

    static async Task<Dictionary<string, Dictionary<string, string>>> NamesAsync(AppDb db, List<ClientAccess> acc)
    {
        List<string> C(string k) => acc.Where(a => Kind(a.Type) == k).Select(a => a.Code!).Distinct().ToList();
        var goodCodes = C("good"); var prodCodes = C("producer"); var orgCodes = C("org");
        return new()
        {
            ["good"] = await db.ImpGoods.AsNoTracking().Where(x => goodCodes.Contains(x.Code)).GroupBy(x => x.Code).Select(g => new { g.Key, N = g.Min(x => x.Name)! }).ToDictionaryAsync(x => x.Key, x => x.N),
            ["producer"] = await db.ImpProducers.AsNoTracking().Where(x => prodCodes.Contains(x.Code)).GroupBy(x => x.Code).Select(g => new { g.Key, N = g.Min(x => x.Name)! }).ToDictionaryAsync(x => x.Key, x => x.N),
            ["org"] = await db.ImpOrgs.AsNoTracking().Where(x => orgCodes.Contains(x.Code)).GroupBy(x => x.Code).Select(g => new { g.Key, N = g.Min(x => x.Name)! }).ToDictionaryAsync(x => x.Key, x => x.N),
        };
    }

    static Dictionary<string, List<string>> Format(List<ClientAccess> acc, Dictionary<string, Dictionary<string, string>> names)
    {
        List<string> L(string k) => acc.Where(a => Kind(a.Type) == k).Select(a => a.Code!).Distinct()
            .Select(c => c + " : " + (names[k].TryGetValue(c, out var n) ? n : "")).OrderBy(x => x[(x.IndexOf(':') + 1)..].Trim(), StringComparer.Ordinal).ToList();
        return new() { ["good"] = L("good"), ["producer"] = L("producer"), ["org"] = L("org") };
    }
}
