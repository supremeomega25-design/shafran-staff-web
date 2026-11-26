using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// zayavka.php — Murojaatlar. Как в оригинале: карточки только НОВЫХ заявок.
/// Status: 0 yangi, 1 rad etildi (POST ?status=1&id=), 2 tasdiqlandi → задача (zayavka_confirm.php?id= → doska_new.php?zayavka=).
/// ?id_zay= — одна заявка (любой статус), ?all=1 — история.
/// Видимость: уровень ≤ 3 — все; 4–6 — свой филиал и свои.
public class ZayavkaModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<Zayavka> Rows { get; set; } = new();
    public bool One { get; set; }
    public bool All { get; set; }

    IQueryable<Zayavka> Visible()
    {
        var q = Db.Zayavkas.AsNoTracking().Include(x => x.Branch).Include(x => x.Author).AsQueryable();
        if (!U.IsManager) { var me = Me.Id; var br = Me.BranchId; q = q.Where(x => x.AuthorId == me || (br != null && x.BranchId == br)); }
        return q;
    }

    public async Task<IActionResult> OnGetAsync(int? id_zay, int? all, int? status, int? id)
    {
        // Rad etish — ссылка оригинала zayavka.php?status=1&id=
        if (status == 1 && id is int rid)
        {
            if (!U.IsManager) return Denied();
            if (await Db.Zayavkas.FindAsync(rid) is { Status: 0 } rz) { rz.Status = 1; rz.DecidedById = Me.Id; rz.DecidedAt = Clock.Now; await Db.SaveChangesAsync(); }
            return Redirect("/zayavka.php");
        }
        var q = Visible();
        if (id_zay is int zid)
        {
            One = true;
            Rows = await q.Where(x => x.Id == zid).ToListAsync();
            return Page(); // как в оригинале: несуществующая заявка — пустая страница, не 403
        }
        All = all == 1;
        if (!All) q = q.Where(x => x.Status == 0);
        Rows = await q.OrderByDescending(x => x.Id).Take(All ? 500 : 1000).ToListAsync();
        return Page();
    }

    /// Rad etish: POST zayavka.php?status=1&id=
    public async Task<IActionResult> OnPostAsync(int? status, int? id)
    {
        if (!U.IsManager) return Denied();
        if (status == 1 && id is int zid && await Db.Zayavkas.FindAsync(zid) is { Status: 0 } z)
        {
            z.Status = 1; z.DecidedById = Me.Id; z.DecidedAt = Clock.Now;
            await Db.SaveChangesAsync();
        }
        return Redirect("/zayavka.php");
    }
}

/// zayavka_new.php — POST {filial_id, text}
public class ZayavkaNewModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public List<Branch> Branches { get; set; } = new();

    public async Task OnGetAsync()
    {
        var q = Db.Branches.AsNoTracking().Where(x => x.IsActive);
        if (!U.IsManager && Me.BranchId is int b) q = q.Where(x => x.Id == b);
        Branches = await q.OrderBy(x => x.Id).ToListAsync();
    }

    public async Task<IActionResult> OnPostAsync(int filial_id, string? text)
    {
        if (Me.BranchId is int own) filial_id = own; // как в оригинале: заявка всегда от своего филиала
        if (!string.IsNullOrWhiteSpace(text) && await Db.Branches.AnyAsync(x => x.Id == filial_id))
        {
            Db.Zayavkas.Add(new Zayavka { BranchId = filial_id, AuthorId = Me.Id, Text = text.Trim(), CreatedAt = Clock.Now });
            await Db.SaveChangesAsync();
        }
        return Redirect("/zayavka.php");
    }
}

/// zayavka_confirm.php?id= — «Tasdiqlash»: открывает создание задачи с текстом заявки
public class ZayavkaConfirmModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public async Task<IActionResult> OnGetAsync(int id)
    {
        if (!U.IsManager) return Denied();
        var z = await Db.Zayavkas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (z == null) return NotFound();
        return Redirect(z.Status == 0 ? "/doska_new.php?zayavka=" + id : "/zayavka.php?id_zay=" + id);
    }
}
