using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// client_list.php — Mijozlar, как в оригинале: карточка на каждого клиента (имя, телефон) и его доступы —
/// по строке на каждый доступ: Mahsulotlar / Ishlab chiqaruvchilar / Ta'minotchilar («КОД : НАЗВАНИЕ», остальные колонки «-»).
/// Менеджер видит всех клиентов, клиент — только себя.
public class ClientListModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<Staff> Clients { get; set; } = new();
    public Dictionary<int, Dictionary<string, List<string>>> Lists { get; set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        if (U.IsManager) Clients = await ClientCtx.ClientsAsync(Db);
        else if (U.Me is { Access: AccessLevel.Mijoz } me) Clients = new() { me };
        else return Denied();
        Clients = Clients.OrderBy(x => x.FullName.Trim(), StringComparer.Ordinal).ToList();
        Lists = await ClientCtx.ListAllAsync(Db, Clients.Select(x => x.Id));
        return Page();
    }
}
