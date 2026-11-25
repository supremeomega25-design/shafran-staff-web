using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// client_admin.php — Ruxsat. Как в оригинале: POST {client, type: good | producer | org | off}.
/// Шаг 2: отметить коды (codes[]) нужного списка → доступы клиента заменяются выбранными; off — снять все доступы.
/// Дополнительно type = upload — право загружать XML (client.php).
public class ClientAdminModel(AppDb db, UserCtx u, ILogger<ClientAdminModel> log) : AppPage(db, u)
{
    public List<Staff> Clients { get; set; } = new();
    public Staff? Client { get; set; }
    public string? Type { get; set; }
    public record Item(string Code, string Name, bool On);
    public List<Item> Items { get; set; } = new();
    public string? Q { get; set; }
    public bool CanUpload { get; set; }

    async Task<IActionResult?> LoadAsync(int? client, string? type, string? q)
    {
        if (!U.IsAdmin) return Denied();
        Clients = await Db.Staff.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Access == AccessLevel.Mijoz ? 0 : 1).ThenBy(x => x.FullName).ToListAsync();
        Q = q;
        if (client is not int cid) return null;
        Client = await Db.Staff.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cid);
        if (Client == null) return NotFound();
        CanUpload = await Db.ClientAccess.AnyAsync(x => x.StaffId == cid && x.Type == "upload");
        Type = type is "good" or "producer" or "org" ? type : null;
        if (Type == null) return null;
        var on = (await Db.ClientAccess.AsNoTracking().Where(x => x.StaffId == cid && (x.Type == Type || (Type == "org" && x.Type == "supplier")))
            .Select(x => x.Code!).ToListAsync()).ToHashSet();
        var s = q?.Trim().ToLower();
        List<(string Code, string Name)> src = Type switch
        {
            "good" => (await Db.ImpGoods.AsNoTracking().Where(x => s == null || x.Name.ToLower().Contains(s) || x.Code == s || on.Contains(x.Code))
                .Select(x => new { x.Code, x.Name }).Take(3000).ToListAsync()).Select(x => (x.Code, x.Name)).ToList(),
            "producer" => (await Db.ImpProducers.AsNoTracking().Select(x => new { x.Code, x.Name }).ToListAsync()).Select(x => (x.Code, x.Name)).ToList(),
            _ => (await Db.ImpOrgs.AsNoTracking().Select(x => new { x.Code, x.Name }).ToListAsync()).Select(x => (x.Code, x.Name)).ToList(),
        };
        // коды из доступа, которых нет в справочниках (ещё не загружены GOOD/ORG/PRODUCER), тоже показываем
        foreach (var c in on.Where(c => src.All(x => x.Code != c))) src.Add((c, ""));
        Items = src.GroupBy(x => x.Code).Select(g => new Item(g.Key, g.First().Name, on.Contains(g.Key)))
            .Where(x => x.On || s == null || x.Name.ToLower().Contains(s) || x.Code == s)
            .OrderByDescending(x => x.On).ThenBy(x => x.Name).ToList();
        return null;
    }

    public async Task<IActionResult> OnGetAsync(int? client, string? type, string? q) => await LoadAsync(client, type, q) ?? Page();

    /// Шаг 1 (как форма оригинала): выбрать клиента и тип
    public async Task<IActionResult> OnPostAsync(int? client, string? type)
    {
        if (!U.IsAdmin) return Denied();
        if (client == null) return Redirect("/client_admin.php");
        if (type == "off")
        {
            await Db.ClientAccess.Where(x => x.StaffId == client && x.Type != "upload").ExecuteDeleteAsync();
            log.LogInformation("Ruxsat: все доступы клиента {Client} сняты ({By})", client, Me.Login);
            return Redirect($"/client_admin.php?client={client}");
        }
        return Redirect($"/client_admin.php?client={client}&type={type}");
    }

    /// Шаг 2: сохранить отмеченные коды списка type (неотмеченные из показанных — снимаются)
    public async Task<IActionResult> OnPostSaveAsync(int client, string type, string[] codes, string[] shown, string? q)
    {
        if (!U.IsAdmin) return Denied();
        if (type is not ("good" or "producer" or "org")) return Redirect("/client_admin.php?client=" + client);
        var have = await Db.ClientAccess.Where(x => x.StaffId == client && (x.Type == type || (type == "org" && x.Type == "supplier"))).ToListAsync();
        var want = codes.ToHashSet();
        foreach (var a in have.Where(a => shown.Contains(a.Code) && !want.Contains(a.Code!))) Db.ClientAccess.Remove(a);
        foreach (var c in want.Where(c => have.All(a => a.Code != c))) Db.ClientAccess.Add(new ClientAccess { StaffId = client, Type = type, Code = c });
        await Db.SaveChangesAsync();
        log.LogInformation("Ruxsat: клиент {Client}, {Type}: {N} кодов ({By})", client, type, want.Count, Me.Login);
        return Redirect($"/client_admin.php?client={client}&type={type}&q={Uri.EscapeDataString(q ?? "")}");
    }

    public async Task<IActionResult> OnPostUploadAsync(int client, bool on)
    {
        if (!U.IsAdmin) return Denied();
        await Db.ClientAccess.Where(x => x.StaffId == client && x.Type == "upload").ExecuteDeleteAsync();
        if (on) { Db.ClientAccess.Add(new ClientAccess { StaffId = client, Type = "upload" }); await Db.SaveChangesAsync(); }
        return Redirect("/client_admin.php?client=" + client);
    }
}
