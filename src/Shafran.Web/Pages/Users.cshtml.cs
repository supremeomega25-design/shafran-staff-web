using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// users.php — Foydalanuvchilar (уровень ≤ 2).
/// POST {login, name, pass, place, level} — новый пользователь (как в оригинале);
/// POST {doit=1, id} — редактировать (→ staff_info.php?id=).
public class UsersModel(AppDb db, UserCtx u, ILogger<UsersModel> log) : AppPage(db, u)
{
    public List<Staff> Rows { get; set; } = new();
    public List<Branch> Branches { get; set; } = new();
    public string? Error { get; set; }
    [TempData] public string? Msg { get; set; }

    async Task LoadAsync()
    {
        Rows = await Db.Staff.AsNoTracking().Include(x => x.Branch).OrderBy(x => x.Id).ToListAsync();
        Branches = await Db.Branches.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!U.IsAdmin) return Denied();
        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? doit, int? id, string? login, string? name, string? pass, int? place, int? level)
    {
        if (!U.IsAdmin) return Denied();
        if (doit == 1 && id != null) return Redirect("/staff_info.php?id=" + id);

        login = login?.Trim(); name = name?.Trim();
        if (string.IsNullOrEmpty(login) || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(pass))
            Error = "Login, ism va parol kerak";
        else if (await Db.Staff.AnyAsync(x => x.Login == login))
            Error = "Login band: " + login;
        if (Error != null) { await LoadAsync(); return Page(); }

        var lvl = level is >= 1 and <= 6 ? level.Value : 6;
        if (lvl < U.Level) lvl = U.Level;
        var s = new Staff
        {
            Id = (await Db.Staff.MaxAsync(x => (int?)x.Id) ?? 0) + 1,
            Login = login!, FullName = name!, BranchId = place, Access = (AccessLevel)lvl, IsActive = true
        };
        s.PasswordHash = new PasswordHasher<Staff>().HashPassword(s, pass!);
        Db.Staff.Add(s);
        await Db.SaveChangesAsync();
        log.LogInformation("users.php: создан пользователь {Id} {Login} (уровень {Level}) — {By}", s.Id, s.Login, lvl, Me.Login);
        return Redirect("/users.php#u" + s.Id);
    }
}

/// users_import.php — перенос пользователей с оригинала с теми же ID.
/// JSON (массив) готовит скрипт, который запускается в браузере на странице users.php оригинала; пароли хэшируются здесь,
/// в открытом виде нигде не сохраняются. Существующие ID обновляются, новые создаются.
public class UsersImportModel(AppDb db, UserCtx u, ILogger<UsersImportModel> log) : AppPage(db, u)
{
    public string? Result { get; set; }
    public List<string> Warnings { get; set; } = new();

    public record Row(int id, string? login, string? name, string? place, string? position, string? status, string? mode,
        string? rating, string? salary, string? phone, string? level, string? active, string? birth, string? gender,
        string? telegram, string? nail, string? pass, string? extra);

    public IActionResult OnGet() => U.IsAdmin ? Page() : Denied();

    public async Task<IActionResult> OnPostAsync(IFormFile? file, bool keepPasswords = true)
    {
        if (!U.IsAdmin) return Denied();
        if (file == null || file.Length == 0) { Result = "Fayl tanlanmadi"; return Page(); }
        List<Row>? rows;
        try
        {
            await using var st = file.OpenReadStream();
            rows = await JsonSerializer.DeserializeAsync<List<Row>>(st);
        }
        catch (JsonException ex) { Result = "JSON xato: " + ex.Message; return Page(); }
        if (rows == null || rows.Count == 0) { Result = "Bo'sh fayl"; return Page(); }

        var branches = await Db.Branches.AsNoTracking().ToListAsync();
        static string N(string? s) => new string((s ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        int? BranchId(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var n = N(name);
            return branches.FirstOrDefault(b => N(b.Name) == n)?.Id;
        }
        static decimal Dec(string? s) => decimal.TryParse((s ?? "").Replace(" ", "").Replace(",", ""), System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;

        var hasher = new PasswordHasher<Staff>();
        var existing = await Db.Staff.ToDictionaryAsync(x => x.Id);
        var logins = existing.Values.ToDictionary(x => x.Login, x => x.Id, StringComparer.Ordinal);
        int added = 0, updated = 0, skipped = 0;
        foreach (var r in rows)
        {
            var login = r.login?.Trim();
            if (r.id <= 0 || string.IsNullOrEmpty(login)) { skipped++; continue; }
            if (logins.TryGetValue(login, out var other) && other != r.id)
            {
                // логин занят другим ID (например, локальный admin = 0) — переименуем перенесённого
                Warnings.Add($"ID {r.id}: login «{login}» band (ID {other}) → «{login}_{r.id}»");
                login = login + "_" + r.id;
            }
            var isNew = !existing.TryGetValue(r.id, out var s);
            s ??= new Staff { Id = r.id };
            if (s.Id == Me.Id) { skipped++; Warnings.Add($"ID {r.id}: o'zingiz — o'tkazib yuborildi"); continue; }
            if (s.Login != login) { logins.Remove(s.Login); logins[login] = s.Id; }
            s.Login = login; s.FullName = r.name?.Trim() ?? login;
            var bid = BranchId(r.place);
            if (bid == null && !string.IsNullOrWhiteSpace(r.place)) Warnings.Add($"ID {r.id}: filial «{r.place}» topilmadi");
            s.BranchId = bid;
            s.Position = Empty(r.position); s.Status = Empty(r.status);
            (s.WorkStart, s.WorkEnd) = StaffInfoModel.ParseMode(r.mode);
            s.Rating = Dec(r.rating); s.Salary = Dec(r.salary); s.Phone = Empty(r.phone);
            s.Access = int.TryParse(r.level, out var l) && l is >= 1 and <= 6 ? (AccessLevel)l : AccessLevel.Farmatsevt;
            s.IsActive = !(r.active ?? "").Contains("уволен", StringComparison.OrdinalIgnoreCase);
            s.BirthDate = DateOnly.TryParse(r.birth, System.Globalization.CultureInfo.InvariantCulture, out var bd) && bd.Year > 1900 ? bd : null;
            s.Gender = Empty(r.gender);
            s.TelegramId = Empty(r.telegram) is "0" ? null : Empty(r.telegram);
            s.NailId = Empty(r.nail) is "0" ? null : Empty(r.nail);
            s.Extra = int.TryParse(r.extra, out var ex) ? ex : 0;
            if (!string.IsNullOrEmpty(r.pass) && (isNew || keepPasswords)) s.PasswordHash = hasher.HashPassword(s, r.pass);
            if (isNew)
            {
                if (string.IsNullOrEmpty(s.PasswordHash)) s.PasswordHash = hasher.HashPassword(s, Guid.NewGuid().ToString("N")); // без пароля вход закрыт
                Db.Staff.Add(s); existing[s.Id] = s; added++;
            }
            else updated++;
        }
        await Db.SaveChangesAsync();
        log.LogInformation("users_import: +{Added}, обновлено {Updated}, пропущено {Skipped} — {By}", added, updated, skipped, Me.Login);
        Result = $"Qo'shildi: {added}, yangilandi: {updated}, o'tkazib yuborildi: {skipped}";
        return Page();
    }

    static string? Empty(string? s) => string.IsNullOrWhiteSpace(s) || s.Trim() == "-" ? null : s.Trim();
}
