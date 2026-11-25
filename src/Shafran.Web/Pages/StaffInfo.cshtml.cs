using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// staff_info.php?id= — карточка пользователя (редактирование всех полей users.php). Уровень ≤ 2.
public class StaffInfoModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public Staff Item { get; set; } = new();
    public List<Branch> Branches { get; set; } = new();
    public string? Error { get; set; }

    public class Form
    {
        public int Id { get; set; }
        public bool IsNew { get; set; }
        public string FullName { get; set; } = "";
        public string Login { get; set; } = "";
        public string? Password { get; set; }
        public int? BranchId { get; set; }
        public string? Position { get; set; }
        public string? Status { get; set; }
        public string? WorkMode { get; set; }
        public decimal Rating { get; set; }
        public decimal Salary { get; set; }
        public string? Phone { get; set; }
        public DateOnly? BirthDate { get; set; }
        public string? Gender { get; set; }
        public int Access { get; set; } = 6;
        public string? TelegramId { get; set; }
        public string? NailId { get; set; }
        public int Extra { get; set; }
        public string? Code { get; set; }
        public bool IsActive { get; set; }
    }

    /// "08:00 - 23:59" → (08:00, 23:59)
    public static (TimeOnly?, TimeOnly?) ParseMode(string? s)
    {
        var p = (s ?? "").Split('-', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        static TimeOnly? T(string x) => TimeOnly.TryParse(x, CultureInfo.InvariantCulture, out var t) ? t : null;
        return p.Length == 2 ? (T(p[0]), T(p[1])) : (null, null);
    }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (!U.IsAdmin) return Denied();
        Branches = await Db.Branches.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        if (id is int i)
        {
            var s = await Db.Staff.AsNoTracking().FirstOrDefaultAsync(x => x.Id == i);
            if (s == null) return NotFound();
            Item = s;
        }
        else Item = new Staff { Id = -1 };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromForm] Form f)
    {
        if (!U.IsAdmin) return Denied();
        Branches = await Db.Branches.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        var s = f.IsNew ? new Staff() : await Db.Staff.FirstOrDefaultAsync(x => x.Id == f.Id);
        if (s == null) return NotFound();
        // уровень 1 может менять только уровень 1
        if (!f.IsNew && s.Access == AccessLevel.Uchreditel && U.Level > 1) return Denied();

        var login = f.Login.Trim();
        if (await Db.Staff.AnyAsync(x => x.Login == login && (f.IsNew || x.Id != f.Id)))
        {
            Error = "Login band: " + login; Item = s; return Page();
        }
        s.FullName = f.FullName.Trim(); s.Login = login; s.BranchId = f.BranchId;
        s.Position = f.Position?.Trim(); s.Status = f.Status; (s.WorkStart, s.WorkEnd) = ParseMode(f.WorkMode);
        s.Rating = f.Rating; s.Salary = f.Salary; s.Phone = f.Phone?.Trim(); s.BirthDate = f.BirthDate;
        s.Gender = string.IsNullOrEmpty(f.Gender) ? null : f.Gender;
        var lvl = Enum.IsDefined(typeof(AccessLevel), f.Access) ? (AccessLevel)f.Access : AccessLevel.Farmatsevt;
        if ((int)lvl < U.Level) lvl = (AccessLevel)U.Level; // нельзя дать больше прав, чем у себя
        s.Access = lvl;
        s.TelegramId = Clean(f.TelegramId); s.NailId = Clean(f.NailId); s.Extra = f.Extra; s.Code = Clean(f.Code);
        s.IsActive = f.IsNew || f.IsActive;
        if (s.Id == Me.Id && !f.IsNew) { s.IsActive = true; s.Access = Me.Access; } // себя не отключить и не понизить
        if (!string.IsNullOrEmpty(f.Password)) s.PasswordHash = new PasswordHasher<Staff>().HashPassword(s, f.Password);
        if (f.IsNew)
        {
            if (string.IsNullOrEmpty(f.Password)) { Error = "Parol?"; Item = s; return Page(); }
            s.Id = (await Db.Staff.MaxAsync(x => (int?)x.Id) ?? 0) + 1;
            Db.Staff.Add(s);
        }
        await Db.SaveChangesAsync();
        return Redirect("/users.php#u" + s.Id);
    }

    static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) || v.Trim() == "0" ? null : v.Trim();
}
