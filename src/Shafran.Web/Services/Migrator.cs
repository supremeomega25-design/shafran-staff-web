using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;

namespace Shafran.Web.Services;

/// Перенос данных со старого сайта из файла shafran_migrate.json (собран только чтением страниц оригинала).
/// Пароли в файле отсутствуют: у новых пользователей вход закрыт, пока не загружен users.json (users_import.php)
/// или админ не задаст пароль. Повторный запуск безопасен: записи с теми же ID обновляются, а не дублируются.
public class Migrator(AppDb db, ILogger<Migrator> log)
{
    public class Report
    {
        public Dictionary<string, int> Counts { get; } = new();
        public List<string> Warnings { get; } = new();
        public void Add(string k, int n = 1) => Counts[k] = Counts.GetValueOrDefault(k) + n;
        public void Warn(string w) { if (Warnings.Count < 300) Warnings.Add(w); }
    }

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string N(string? s) => Regex.Replace((s ?? "").ToUpperInvariant(), @"[^\p{L}\p{N}]", "");
    static string S(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
    static string? Null(string s) => string.IsNullOrWhiteSpace(s) || s == "-" ? null : s;
    static decimal Dec(string s) => decimal.TryParse(Regex.Replace(s ?? "", @"[^\d\.\-]", ""), NumberStyles.Number, Inv, out var d) ? d : 0;
    static DateOnly? Date(string s) => DateOnly.TryParseExact(s, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d) ? d : null;

    Dictionary<string, int> _people = new();
    List<(string Norm, int Id)> _peopleList = new();
    List<Branch> _branches = new();

    int? Person(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return _people.TryGetValue(N(name), out var id) ? id : null;
    }

    /// "Шахбоз Мамасалиев Гулбахор Кодирова" → (первый известный человек, остаток)
    (int? first, string rest) PersonPrefix(string text)
    {
        var n = N(text);
        foreach (var (norm, id) in _peopleList.OrderByDescending(x => x.Norm.Length))
            if (norm.Length > 0 && n.StartsWith(norm))
            {
                // отрезаем столько слов, сколько символов совпало
                var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var acc = ""; var i = 0;
                while (i < words.Length && N(acc).Length < norm.Length) acc += words[i++] + " ";
                return (id, string.Join(' ', words.Skip(i)));
            }
        return (null, text);
    }

    int? BranchByName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var n = N(name);
        return _branches.FirstOrDefault(b => N(b.Name) == n)?.Id
            ?? _branches.Where(b => N(b.Name).Length > 2 && (n.StartsWith(N(b.Name)) || N(b.Name).StartsWith(n))).OrderByDescending(b => b.Name.Length).FirstOrDefault()?.Id;
    }

    public async Task<Report> RunAsync(Stream json, CancellationToken ct)
    {
        var rep = new Report();
        using var doc = await JsonDocument.ParseAsync(json, cancellationToken: ct);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Bu shafran_migrate_*.json emas (users.json ni /users_import.php ga yuklang)");
        var root = doc.RootElement.TryGetProperty("data", out var dd) ? dd : doc.RootElement;
        db.ChangeTracker.Clear();
        _branches = await db.Branches.AsNoTracking().ToListAsync(ct);
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        // ошибка в одном разделе не останавливает остальные: раздел пропускается, причина — в предупреждениях
        async Task Step(string name, Func<Task> run)
        {
            try { await run(); }
            catch (Exception ex)
            {
                log.LogError(ex, "Migrate: раздел {Name}", name);
                rep.Warn($"{name}: XATO — {ex.GetBaseException().Message}");
                db.ChangeTracker.Clear();
            }
        }

        if (root.TryGetProperty("users", out var users)) await Step("users", () => UsersAsync(users, rep, ct));
        if (root.TryGetProperty("clients", out var clients)) await Step("clients", () => ClientsAsync(clients, rep, ct));
        await LoadPeopleAsync(ct);
        if (root.TryGetProperty("fin_org", out var orgs)) await Step("fin_org", () => FinOrgsAsync(orgs, rep, ct));
        if (root.TryGetProperty("projects", out var pr)) await Step("projects", () => ProjectsAsync(pr, rep, ct));
        if (root.TryGetProperty("tasks", out var tasks)) await Step("tasks", () => TasksAsync(tasks, rep, ct));
        if (root.TryGetProperty("archive", out var arch)) await Step("archive", () => ArchiveAsync(arch, rep, ct));
        if (root.TryGetProperty("zayavka", out var z)) await Step("zayavka", () => ZayavkaAsync(z, rep, ct));
        if (root.TryGetProperty("fin_zayavka", out var fz)) await Step("fin_zayavka", () => FinZayavkaAsync(fz, rep, ct));
        if (root.TryGetProperty("orders", out var ord)) await Step("orders", () => OrdersAsync(ord, rep, ct));
        if (root.TryGetProperty("subreport", out var sr)) await Step("subreport", () => SubreportAsync(sr, rep, ct));
        if (root.TryGetProperty("viola", out var vi)) await Step("viola", () => ViolaAsync(vi, rep, ct));
        if (root.TryGetProperty("viola_full", out var vf)) await Step("viola_full", () => ViolaFullAsync(vf, rep, ct));
        if (root.TryGetProperty("doska_deleted", out var dDel)) await Step("doska_deleted", () => DoskaDeletedAsync(dDel, rep, ct));
        if (root.TryGetProperty("sales_monthly_orig", out var smo)) await Step("sales_monthly_orig", () => MetaAsync("sales_monthly_orig", smo, rep, ct));
        if (root.TryGetProperty("subreport_opening", out var so)) await Step("subreport_opening", () => SubreportOpeningAsync(so, rep, ct));
        if (root.TryGetProperty("cash_places", out var cp)) await Step("cash_places", () => CashPlacesAsync(cp, rep, ct));
        if (root.TryGetProperty("staff_log", out var sl)) await Step("staff_log", () => StaffLogAsync(sl, rep, ct));
        // состояние оригинала «сейчас»: какие задачи и заявки ещё открыты (остальные — закрыты/обработаны)
        if (root.TryGetProperty("doska_open", out var dop)) await Step("doska_open", () => DoskaOpenAsync(dop, rep, ct));
        if (root.TryGetProperty("zayavka_open", out var zop)) await Step("zayavka_open", () => ZayavkaOpenAsync(zop, rep, ct));
        foreach (var (key, scope) in new[] { ("line_edit.php", "doska"), ("client_line_edit.php", "client") })
            if (root.TryGetProperty(key, out var le)) await Step(key, () => AnnouncementAsync(le, scope, rep, ct));

        await ResetSequencesAsync(ct);
        db.ChangeTracker.AutoDetectChangesEnabled = true;
        log.LogInformation("Migrate: {Counts}; предупреждений {W}", string.Join(", ", rep.Counts.Select(kv => kv.Key + "=" + kv.Value)), rep.Warnings.Count);
        return rep;
    }

    async Task Save(CancellationToken ct) { db.ChangeTracker.DetectChanges(); await db.SaveChangesAsync(ct); db.ChangeTracker.Clear(); }

    async Task LoadPeopleAsync(CancellationToken ct)
    {
        var all = await db.Staff.AsNoTracking().Select(x => new { x.Id, x.FullName, x.IsActive }).ToListAsync(ct);
        _people = new();
        // при одинаковых именах предпочитаем активного
        foreach (var p in all.OrderBy(x => x.IsActive ? 1 : 0)) _people[N(p.FullName)] = p.Id;
        _peopleList = _people.Select(kv => (kv.Key, kv.Value)).ToList();
    }

    static string NoLogin() => new PasswordHasher<Staff>().HashPassword(new Staff(), Guid.NewGuid().ToString("N"));

    async Task UsersAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var existing = await db.Staff.ToDictionaryAsync(x => x.Id, ct);
        var logins = existing.Values.ToDictionary(x => x.Login, x => x.Id);
        foreach (var u in arr.EnumerateArray())
        {
            var id = u.GetProperty("id").GetInt32();
            var login = S(u, "login");
            if (id <= 0 || login == "") continue;
            if (logins.TryGetValue(login, out var other) && other != id) { rep.Warn($"user {id}: login «{login}» band (ID {other}) → «{login}_{id}»"); login += "_" + id; }
            var isNew = !existing.TryGetValue(id, out var s);
            s ??= new Staff { Id = id, PasswordHash = NoLogin() };
            if (s.Login != login) { logins.Remove(s.Login); logins[login] = id; }
            s.Login = login; s.FullName = S(u, "name").Length > 0 ? S(u, "name") : login;
            var place = S(u, "place"); s.BranchId = BranchByName(place);
            if (s.BranchId == null && place != "") rep.Warn($"user {id}: filial «{place}» topilmadi");
            s.Position = Null(S(u, "position")); s.Status = Null(S(u, "status"));
            (s.WorkStart, s.WorkEnd) = Pages.StaffInfoModel.ParseMode(S(u, "mode"));
            s.Rating = Dec(S(u, "rating")); s.Salary = Dec(S(u, "salary")); s.Phone = Null(S(u, "phone"));
            s.Access = int.TryParse(S(u, "level"), out var l) && l is >= 1 and <= 7 ? (AccessLevel)l : AccessLevel.Farmatsevt;
            s.IsActive = !S(u, "active").Contains("уволен");
            s.BirthDate = Date(S(u, "birth")) is { Year: > 1900 } b ? b : null;
            s.Gender = Null(S(u, "gender"));
            s.TelegramId = Null(S(u, "telegram")) is "0" ? null : Null(S(u, "telegram"));
            s.NailId = Null(S(u, "nail")) is "0" ? null : Null(S(u, "nail"));
            s.Extra = int.TryParse(S(u, "extra"), out var ex) ? ex : 0;
            if (isNew) { db.Staff.Add(s); existing[id] = s; rep.Add("users+"); } else { db.Staff.Update(s); rep.Add("users~"); }
        }
        await Save(ct);
    }

    /// Клиенты Mijoz — отдельные аккаунты оригинала (в users.php не показаны), ID те же
    async Task ClientsAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var existing = await db.Staff.ToDictionaryAsync(x => x.Id, ct);
        var logins = existing.Values.Select(x => x.Login).ToHashSet();
        foreach (var c in arr.EnumerateArray())
        {
            var id = c.GetProperty("id").GetInt32();
            var name = S(c, "name");
            if (!existing.TryGetValue(id, out var s))
            {
                var login = "mijoz" + id;
                while (logins.Contains(login)) login += "_";
                s = new Staff { Id = id, FullName = name, Login = login, Access = AccessLevel.Mijoz, IsActive = true, PasswordHash = NoLogin(), Position = "Mijoz" };
                db.Staff.Add(s); existing[id] = s; logins.Add(login); rep.Add("clients+");
            }
            else if (s.Access == AccessLevel.Mijoz) { s.FullName = name; db.Staff.Update(s); rep.Add("clients~"); }
            if (S(c, "tel") is { Length: > 0 } tel) s.Phone = tel;   // телефон из client_list.php
            else rep.Warn($"mijoz {id} «{name}»: bu ID xodimda band ({s.FullName}) — doступlar unga yoziladi");
        }
        await Save(ct);

        // доступы: заменяются целиком тем, что сейчас в оригинале
        var ids = arr.EnumerateArray().Select(c => c.GetProperty("id").GetInt32()).ToList();
        await db.ClientAccess.Where(x => ids.Contains(x.StaffId) && x.Type != "upload").ExecuteDeleteAsync(ct);
        foreach (var c in arr.EnumerateArray())
        {
            var id = c.GetProperty("id").GetInt32();
            foreach (var type in new[] { "good", "producer", "org" })
            {
                if (!c.TryGetProperty(type, out var list)) continue;
                foreach (var code in list.EnumerateArray().Select(v => v.GetString() ?? "")
                             .Select(v => v.Contains(':') ? v[..v.IndexOf(':')].Trim() : v.Trim()).Where(v => v.Length > 0).Distinct())
                {
                    db.ClientAccess.Add(new ClientAccess { StaffId = id, Type = type, Code = code });
                    rep.Add("access." + type);
                }
            }
        }
        await Save(ct);
    }

    async Task FinOrgsAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var have = await db.FinOrgs.ToDictionaryAsync(x => x.Id, ct);
        foreach (var r in arr.EnumerateArray())
        {
            if (!int.TryParse(r[0].GetString(), out var id)) continue;
            var name = r[1].GetString()?.Trim() ?? "";
            if (have.TryGetValue(id, out var o)) { if (o.Name != name) { o.Name = name; db.FinOrgs.Update(o); } }
            else { var nf = new FinOrg { Id = id, Name = name }; db.FinOrgs.Add(nf); have[id] = nf; rep.Add("fin_org+"); }
        }
        await Save(ct);
    }

    async Task ProjectsAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var have = (await db.Projects.Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        foreach (var r in arr.EnumerateArray())
        {
            var c = r.EnumerateArray().Select(x => x.GetString() ?? "").ToList();
            if (c.Count < 3 || !int.TryParse(c[0], out var id) || !have.Add(id)) continue;
            var author = Person(c[2]);
            if (author == null) { rep.Warn($"loyiha {id}: muallif «{c[2]}» topilmadi"); author = 0; }
            var closed = c.Count > 4 && !c[4].Contains("Yopish");
            db.Projects.Add(new Project { Id = id, Name = c[1], AuthorId = author.Value, CreatedAt = Clock.Now, ClosedAt = closed ? Clock.Now : null });
            rep.Add("projects");
        }
        await Save(ct);
    }

    async Task TasksAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var have = (await db.Tasks.Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        var seen = new HashSet<int>();
        foreach (var t in arr.EnumerateArray())
        {
            var id = t.GetProperty("id").GetInt32();
            if (!seen.Add(id)) continue;
            var isNew = have.Add(id);
            var th = S(t, "th"); var td1 = S(t, "td1"); var td2 = S(t, "td2"); var text = S(t, "text");
            var imgs = t.GetProperty("imgs").EnumerateArray().Select(x => x.GetString() ?? "").ToList();
            var perfName = Regex.Match(th, @"Ijrochi:\s*(.+)$").Groups[1].Value.Trim();
            var deadline = Date(Regex.Match(td1, @"Muddat:\s*(\d{4}-\d{2}-\d{2})").Groups[1].Value) ?? Clock.Today;
            var created = Date(Regex.Match(td1, @"Kiritildi:\s*(\d{4}-\d{2}-\d{2})").Groups[1].Value) ?? deadline;
            var author = Person(Regex.Match(td2, @"Muallif:\s*(.+?)\s*Auditor:").Groups[1].Value);
            var (auditor, rest) = PersonPrefix(Regex.Match(S(t, "requesterRaw").Length > 0 ? "Auditor: " + S(t, "requesterRaw") : td2, @"Auditor:\s*(.+)$").Groups[1].Value
                .Replace("Bajarildi", "").Replace("O'chirish", "").Replace("O'zgartirish", "").Trim());
            var requester = Person(rest.Trim());
            var performer = Person(perfName);
            if (performer == null || author == null) { rep.Warn($"vazifa {id}: ijrochi «{perfName}» yoki muallif topilmadi"); performer ??= 0; author ??= 0; }
            // "1-YUNUS OBOD 7:: matn" — аптека
            int? branch = null;
            var m = Regex.Match(text, @"^(.+?)::\s*");
            if (m.Success) branch = BranchByName(m.Groups[1].Value);
            var pr = imgs.Select(i => Regex.Match(i, @"pr_(\d)")).FirstOrDefault(x => x.Success);
            // Иконки карточки оригинала (сверено с index.php):
            //  у исполнителя: checked.png «Uqidim» (прочитал), checked2.png «Bajardim» (выполнил);
            //  check.png «TASDIQLANDI»: одна — у аудитора, две — у автора и у аудитора; check_zav.png «Qabul qildim» — заявитель принял.
            var read = imgs.Any(i => i.Contains("/checked"));
            var done = imgs.Any(i => i.Contains("/checked2"));
            var checks = imgs.Count(i => Regex.IsMatch(i, @"/check\.(png|svg)"));
            var accepted = imgs.Any(i => i.Contains("/check_zav"));
            var closed = S(t, "mode").Contains("mode=3");
            if (!isNew)
            {
                // карточка с оригинала сейчас — источник правды для статуса уже перенесённой задачи
                var ex = await db.Tasks.FirstAsync(x => x.Id == id, ct);
                var stamp = Clock.Now;
                ex.ReadAt = read || done ? ex.ReadAt ?? stamp : null;
                ex.DoneAt = done ? ex.DoneAt ?? stamp : null;
                ex.AuditedAt = checks >= 1 ? ex.AuditedAt ?? stamp : null;
                ex.AuthorConfirmedAt = checks >= 2 ? ex.AuthorConfirmedAt ?? stamp : null;
                ex.AcceptedAt = accepted ? ex.AcceptedAt ?? stamp : null;
                ex.ClosedAt = closed ? ex.ClosedAt ?? (ex.DoneAt ?? stamp) : null;
                ex.DeletedAt = null;
                if (pr != null) ex.Priority = int.Parse(pr.Groups[1].Value);
                if (performer is int pf && pf != 0) ex.PerformerId = pf;
                ex.Deadline = deadline;
                if (text.Length > 0) ex.Text = text;
                rep.Add("tasks.updated");
                continue;
            }
            var task = new DoskaTask
            {
                Id = id, Text = text, AuthorId = author.Value, PerformerId = performer.Value, AuditorId = auditor ?? author.Value,
                RequesterId = requester, Deadline = deadline, CreatedAt = created.ToDateTime(TimeOnly.MinValue),
                Priority = pr != null ? int.Parse(pr.Groups[1].Value) : 2,
                Category = branch is int b && b != 0 ? TaskCategory.Dorixona : TaskCategory.Ofis, BranchId = branch,
                ZayavkaId = t.TryGetProperty("zayavka", out var zz) && zz.ValueKind == JsonValueKind.Number ? zz.GetInt32() : null,
                ReadAt = read || done ? created.ToDateTime(TimeOnly.MinValue) : null,
                DoneAt = done ? Clock.Now : null,
                AuditedAt = checks >= 1 ? Clock.Now : null,
                AuthorConfirmedAt = checks >= 2 ? Clock.Now : null,
                AcceptedAt = accepted ? Clock.Now : null,
                // закрыты — те, что в «Yakunlangan» (mode=3)
                ClosedAt = closed ? Clock.Now : null
            };
            db.Tasks.Add(task);
            var chat = S(t, "chat").Replace("Comment", "").Trim();
            if (chat.Length > 0)
                db.TaskMessages.Add(new TaskMessage { TaskId = id, AuthorId = author.Value, Text = "[eski saytdan]\n" + chat, CreatedAt = Clock.Now });
            rep.Add("tasks");
        }
        await Save(ct);
    }

    /// Архив задач (doska_edit.php): старые задачи, которых нет на Doska оригинала, — значит, завершены.
    /// Есть только исполнитель, автор (ID), срок, текст, приоритет и чат; дата создания неизвестна — берём срок.
    async Task ArchiveAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var have = (await db.Tasks.Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        var staff = (await db.Staff.Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        int n = 0;
        foreach (var t in arr.EnumerateArray())
        {
            var id = t.GetProperty("id").GetInt32();
            if (!have.Add(id)) continue;
            var text = S(t, "text");
            var pid = t.TryGetProperty("performerId", out var pp) && pp.ValueKind == JsonValueKind.Number ? pp.GetInt32() : 0;
            if (!staff.Contains(pid)) pid = Person(S(t, "performer")) ?? 0;
            var aid = t.TryGetProperty("authorId", out var ap) && ap.ValueKind == JsonValueKind.Number ? ap.GetInt32() : 0;
            if (!staff.Contains(aid)) { rep.Warn($"arxiv {id}: muallif ID {aid} topilmadi"); aid = 0; }
            var deadline = Date(S(t, "deadline")) ?? Clock.Today;
            int? branch = null;
            var m = Regex.Match(text, @"^(.+?)::\s*");
            if (m.Success) branch = BranchByName(m.Groups[1].Value);
            var at = deadline.ToDateTime(TimeOnly.MinValue);
            var created = Date(S(t, "created"))?.ToDateTime(TimeOnly.MinValue) ?? at;
            db.Tasks.Add(new DoskaTask
            {
                Id = id, Text = text, AuthorId = aid, PerformerId = pid, AuditorId = aid, Deadline = deadline, CreatedAt = created,
                Priority = t.TryGetProperty("priority", out var pr) && pr.ValueKind == JsonValueKind.Number ? Math.Clamp(pr.GetInt32(), 1, 3) : 2,
                Category = branch is int b && b != 0 ? TaskCategory.Dorixona : TaskCategory.Ofis, BranchId = branch,
                ReadAt = at, DoneAt = at, ClosedAt = at
            });
            var chat = S(t, "chat");
            if (chat.Length > 0) db.TaskMessages.Add(new TaskMessage { TaskId = id, AuthorId = aid, Text = "[eski saytdan]\n" + chat, CreatedAt = at });
            rep.Add("archive");
            if (++n % 500 == 0) await Save(ct);
        }
        await Save(ct);
    }

    /// viola_full: карточки viola.php целиком — {id, text, date, violator, violatorOk, head, headBy, headOk, author, curator, curatorOk,
    /// admin, adminOk, expl, concl, fine}. Существующие записи с тем же ID перезаписываются.
    async Task ViolaFullAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var at = Clock.Now;
        // список с оригинала полный (viola.php за всё время): записей, которых там нет, у нас тоже быть не должно
        var keep = arr.EnumerateArray().Select(v => v.GetProperty("id").GetInt32()).ToHashSet();
        if (keep.Count > 0)
        {
            var maxId = keep.Max();   // новые, созданные уже на нашем сайте (ID больше), не трогаем
            var extra = await db.Violations.Where(x => !keep.Contains(x.Id) && x.Id <= maxId).ToListAsync(ct);
            db.Violations.RemoveRange(extra);
            if (extra.Count > 0) rep.Add("viola_full-", extra.Count);
        }
        foreach (var v in arr.EnumerateArray())
        {
            var id = v.GetProperty("id").GetInt32();
            var violator = Person(S(v, "violator"));
            if (violator == null) { rep.Warn($"qoidabuzarlik {id}: xodim «{S(v, "violator")}» topilmadi"); continue; }
            bool B(string k) => v.TryGetProperty(k, out var b) && b.ValueKind == JsonValueKind.True;
            var x = await db.Violations.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (x == null) { x = new Violation { Id = id, CreatedAt = at }; db.Violations.Add(x); rep.Add("viola_full+"); } else rep.Add("viola_full~");
            x.ViolatorId = violator.Value; x.AuthorId = Person(S(v, "author")) ?? 0;
            x.Date = Date(S(v, "date")) ?? Clock.Today; x.Text = S(v, "text");
            x.ViolatorOkAt = B("violatorOk") ? x.ViolatorOkAt ?? at : null;
            x.HeadId = Person(S(v, "head")); x.HeadOkById = Person(S(v, "headBy")); x.HeadOkAt = B("headOk") ? x.HeadOkAt ?? at : null;
            x.CuratorId = Person(S(v, "curator")); x.CuratorOkAt = B("curatorOk") ? x.CuratorOkAt ?? at : null;
            x.AdminId = Person(S(v, "admin")); x.AdminOkAt = B("adminOk") ? x.AdminOkAt ?? at : null;
            x.Explanation = Null(S(v, "expl")); x.Conclusion = Null(S(v, "concl"));
            x.Fine = v.TryGetProperty("fine", out var f) && f.TryGetDecimal(out var fd) ? fd : 0;
        }
        await Save(ct);
    }

    /// doska_deleted: ID задач, удалённых на оригинале (doska_edit.php отдаёт пустую форму) — помечаем удалёнными
    async Task DoskaDeletedAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var ids = arr.EnumerateArray().Select(x => x.GetInt32()).ToHashSet();
        foreach (var t in await db.Tasks.Where(x => ids.Contains(x.Id) && x.DeletedAt == null).ToListAsync(ct))
        { t.DeletedAt = Clock.Now; rep.Add("doska_deleted"); }
        await Save(ct);
    }

    /// Сохранить секцию как есть в Meta (например, sales_monthly_orig — итоги продаж по месяцам со старого сайта)
    async Task MetaAsync(string key, JsonElement value, Report rep, CancellationToken ct)
    {
        var m = await db.Meta.FirstOrDefaultAsync(x => x.Key == key, ct);
        if (m == null) db.Meta.Add(new AppMeta { Key = key, Value = value.GetRawText() }); else m.Value = value.GetRawText();
        rep.Add(key);
        await Save(ct);
    }

    public const string OpeningComment = "Boshlang'ich qoldiq (eski sayt, ko'chirilgan davrdan oldingi operatsiyalar)";

    /// subreport_opening: {date, rows: [[организация, сумма]]} — начальные остатки Podotchet.
    /// Оригинал показывает только последние 1000 операций; остатки по организациям у него — за всё время.
    /// Разница записывается одной операцией на организацию датой до первой перенесённой (повторный запуск — заменяет).
    async Task SubreportOpeningAsync(JsonElement o, Report rep, CancellationToken ct)
    {
        var date = Date(S(o, "date")) ?? new DateOnly(2024, 11, 3);
        var orgs = (await db.FinOrgs.AsNoTracking().ToListAsync(ct)).GroupBy(x => N(x.Name)).ToDictionary(g => g.Key, g => g.Min(x => x.Id));
        await db.SubReports.Where(x => x.Comment == OpeningComment).ExecuteDeleteAsync(ct);
        foreach (var r in o.GetProperty("rows").EnumerateArray())
        {
            var name = r[0].GetString() ?? ""; var amount = r[1].GetDecimal();
            if (!orgs.TryGetValue(N(name), out var org)) { rep.Warn($"podotchet qoldig'i: «{name}» topilmadi"); continue; }
            if (amount == 0) continue;
            db.SubReports.Add(new SubReport { Date = date, Type = amount > 0 ? 1 : 2, OrgId = org, Amount = Math.Abs(amount),
                Comment = OpeningComment, AuthorId = 0, CreatedAt = date.ToDateTime(TimeOnly.MinValue) });
            rep.Add("subreport_opening");
        }
        await Save(ct);
    }

    /// cash_places: {updated, by, values: {samar1: …, plastik: …}} — текущие суммы «Прочие» с оригинала (fin_cash_updater.php)
    async Task CashPlacesAsync(JsonElement o, Report rep, CancellationToken ct)
    {
        var places = await Pages.FinCashUpdaterModel.PlacesAsync(db);
        var at = DateTime.TryParse(S(o, "updated"), Inv, System.Globalization.DateTimeStyles.None, out var u) ? u : Clock.Now;
        var by = Person(S(o, "by"));
        foreach (var p in places.Where(x => x.Code != "podotchet"))
            if (o.GetProperty("values").TryGetProperty(p.Code!, out var v) && v.TryGetDecimal(out var d))
            { p.Amount = d; p.UpdatedAt = at; p.UpdatedById = by; rep.Add("cash_places"); }
        await Save(ct);
    }

    /// doska_open: ID задач, которые на Doska оригинала сейчас открыты (index.php). Все остальные незакрытые задачи
    /// у нас закрываются: на оригинале они уже выполнены и ушли с доски (в «Yakunlangan» он показывает только последние 30).
    async Task DoskaOpenAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var open = arr.EnumerateArray().Select(x => x.GetInt32()).ToHashSet();
        if (open.Count == 0) { rep.Warn("doska_open bo'sh — o'tkazib yuborildi"); return; }
        var list = await db.Tasks.Where(x => x.ClosedAt == null && x.DeletedAt == null).ToListAsync(ct);
        foreach (var t in list.Where(x => !open.Contains(x.Id)))
        {
            var at = t.DoneAt ?? t.Deadline.ToDateTime(TimeOnly.MinValue);
            t.ReadAt ??= at; t.DoneAt ??= at; t.ClosedAt = at;
            rep.Add("doska_open.closed");
        }
        await Save(ct);
    }

    /// zayavka_open: ID murojaat, которые на оригинале ещё новые (zayavka.php). Остальные «новые» у нас — уже обработаны:
    /// есть задача с этим murojaat → TASDIQLANDI (2), нет → RAD ETILDI (1).
    async Task ZayavkaOpenAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var open = arr.EnumerateArray().Select(x => x.GetInt32()).ToHashSet();
        var tasks = (await db.Tasks.Where(x => x.ZayavkaId != null).Select(x => new { x.Id, Z = x.ZayavkaId!.Value }).ToListAsync(ct))
            .GroupBy(x => x.Z).ToDictionary(g => g.Key, g => g.Min(x => x.Id));
        foreach (var z in await db.Zayavkas.Where(x => x.Status == 0).ToListAsync(ct))
        {
            if (open.Contains(z.Id)) continue;
            if (tasks.TryGetValue(z.Id, out var tid)) { z.Status = 2; z.TaskId = tid; } else z.Status = 1;
            z.DecidedAt ??= Clock.Now;
            rep.Add("zayavka_open.closed");
        }
        await Save(ct);
    }

    /// Карточка: "ТЕКСТ (id: 2868) ФИЛИАЛ Tasdiqlash Rad etish Kiritildi: 2026-11-24 Muallif: ИМЯ"
    async Task ZayavkaAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var have = (await db.Zayavkas.Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        foreach (var z in arr.EnumerateArray())
        {
            var txt = Regex.Replace(S(z, "html"), @"\s+", " ");
            var idm = Regex.Match(txt, @"\(id:\s*(\d+)\)");
            if (!idm.Success) continue;
            var id = int.Parse(idm.Groups[1].Value);
            if (!have.Add(id)) continue;
            var text = txt[..idm.Index].Trim();
            var after = txt[(idm.Index + idm.Length)..];
            var branchPart = Regex.Match(after, @"^\s*(.*?)\s*(?:Tasdiqlash|Kiritildi:)").Groups[1].Value;
            var date = Regex.Match(after, @"Kiritildi:\s*(\d{4}-\d{2}-\d{2}(?:\s+\d{2}:\d{2}(?::\d{2})?)?)").Groups[1].Value;
            var author = Person(Regex.Match(after, @"Muallif:\s*(.+)$").Groups[1].Value);
            var branch = BranchByName(branchPart);
            if (author == null || branch == null) rep.Warn($"murojaat {id}: muallif yoki filial «{branchPart}» topilmadi");
            db.Zayavkas.Add(new Zayavka { Id = id, BranchId = branch ?? 0, AuthorId = author ?? 0, Text = text,
                CreatedAt = date.Length > 0 ? DateTime.Parse(date, Inv) : Clock.Now, Status = 0 });
            rep.Add("zayavka");
        }
        await Save(ct);
    }

    async Task FinZayavkaAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var have = (await db.FinRequests.Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        foreach (var card in arr.EnumerateArray())
        {
            var deadline = Date(Regex.Match(S(card, "head"), @"\d{4}-\d{2}-\d{2}").Value) ?? Clock.Today;
            foreach (var r in card.GetProperty("rows").EnumerateArray())
            {
                var c = r.EnumerateArray().Select(x => x.GetString() ?? "").ToList();
                if (c.Count < 4) continue;
                var idm = Regex.Match(c[0], @"\(id:\s*(\d+)\)");
                if (!idm.Success) continue;
                var id = int.Parse(idm.Groups[1].Value);
                if (!have.Add(id)) continue;
                var dt = Regex.Match(c[2], @"\d{4}-\d{2}-\d{2}");
                var author = Person(dt.Success ? c[2][..dt.Index] : c[2]);
                var orderNo = Regex.Match(c[3], @"№\s*(\d+)");
                var st = c[3].Contains("RAD", StringComparison.OrdinalIgnoreCase) ? 2 : c[3].Contains("TASDIQ", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                db.FinRequests.Add(new FinRequest
                {
                    Id = id, Text = c[0][..idm.Index].Trim(), Amount = Dec(c[1]), AuthorId = author ?? 0, Deadline = deadline,
                    CreatedAt = dt.Success ? DateTime.Parse(dt.Value, Inv) : Clock.Now, Status = st,
                    DecidedAt = st > 0 ? Clock.Now : null, OrderId = orderNo.Success ? int.Parse(orderNo.Groups[1].Value) : null
                });
                if (author == null) rep.Warn($"moliya murojaati {id}: muallif topilmadi");
                rep.Add("fin_zayavka");
            }
        }
        await Save(ct);
    }

    async Task OrdersAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        string Sh(string n) => N(Pages.FinRefs.Short(n));
        var docs = (await db.FinDocTypes.AsNoTracking().ToListAsync(ct)).GroupBy(x => Sh(x.Name)).ToDictionary(g => g.Key, g => g.First().Id);
        var accs = (await db.FinAccounts.AsNoTracking().ToListAsync(ct)).GroupBy(x => Sh(x.Name)).ToDictionary(g => g.Key, g => g.First().Id);
        var arts = (await db.FinArticles.AsNoTracking().ToListAsync(ct)).GroupBy(x => Sh(x.Name)).ToDictionary(g => g.Key, g => g.First().Id);
        var curs = (await db.Currencies.AsNoTracking().ToListAsync(ct)).ToDictionary(x => N(x.Name), x => x.Id);
        var orgs = (await db.FinOrgs.AsNoTracking().ToListAsync(ct)).GroupBy(x => N(x.Name)).ToDictionary(g => g.Key, g => g.Min(x => x.Id));
        var have = (await db.FinOrders.Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        int? Map(Dictionary<string, int> d, string v, string what, int id)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            if (d.TryGetValue(N(v), out var x)) return x;
            rep.Warn($"order {id}: {what} «{v}» topilmadi"); return null;
        }
        int n = 0;
        foreach (var o in arr.EnumerateArray())
        {
            var c = o.GetProperty("c").EnumerateArray().Select(x => x.GetString() ?? "").ToList();
            if (c.Count < 13 || !int.TryParse(c[0], out var id)) continue;
            if (!have.Add(id))
            {
                // уже перенесён: на оригинале мог появиться аудит или касса — обновляем только их
                var am0 = Regex.Match(c[12], @"Auditor:\s*(.+?)(?:\s+Kassir:|$)");
                var km0 = Regex.Match(c[12], @"Kassir:\s*(.+?)\s+(\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})");
                if (!am0.Success && !km0.Success) continue;
                var ex = await db.FinOrders.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (ex == null) continue;
                if (am0.Success && ex.AuditorId == null) { ex.AuditorId = Person(am0.Groups[1].Value); ex.AuditedAt = ex.Date.ToDateTime(TimeOnly.MinValue); rep.Add("orders.updated"); }
                if (km0.Success && ex.CashierId == null) { ex.CashierId = Person(km0.Groups[1].Value); ex.CashedAt = DateTime.Parse(km0.Groups[2].Value, Inv); rep.Add("orders.updated"); }
                continue;
            }
            var doc = Map(docs, c[1], "hujjat", id);
            if (doc == null) { rep.Add("orders.skip"); continue; }
            // "[№NN] Auditor: ИМЯ [Kassir: ИМЯ 2023-07-02 21:10:03]"
            var am = Regex.Match(c[12], @"Auditor:\s*(.+?)(?:\s+Kassir:|$)");
            var km = Regex.Match(c[12], @"Kassir:\s*(.+?)\s+(\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})");
            var reqm = Regex.Match(c[12], @"№\s*(\d+)");
            var auditor = am.Success ? Person(am.Groups[1].Value) : null;
            var date = Date(c[2]) ?? Clock.Today;
            db.FinOrders.Add(new FinOrder
            {
                Id = id, DocTypeId = doc.Value, Date = date,
                FromAccountId = Map(accs, c[3], "hisob", id), FromOrgId = Map(orgs, c[4], "tashkilot", id),
                ToAccountId = Map(accs, c[5], "hisob", id), ToOrgId = Map(orgs, c[6], "tashkilot", id),
                CurrencyId = Map(curs, c[7], "valyuta", id) ?? 1, Amount = Dec(c[8]), Comment = Null(c[9]),
                ArticleId = Map(arts, c[10], "statya", id), AuthorId = Person(c[11]) ?? 0,
                Priority = o.TryGetProperty("pr", out var p) && p.ValueKind == JsonValueKind.Number ? Math.Clamp(p.GetInt32(), 1, 3) : 1,
                CreatedAt = date.ToDateTime(TimeOnly.MinValue),
                AuditorId = auditor, AuditedAt = am.Success ? date.ToDateTime(TimeOnly.MinValue) : null,
                CashierId = km.Success ? Person(km.Groups[1].Value) : null,
                CashedAt = km.Success ? DateTime.Parse(km.Groups[2].Value, Inv) : null,
                RequestId = reqm.Success ? int.Parse(reqm.Groups[1].Value) : null
            });
            rep.Add("orders");
            if (++n % 2000 == 0) await Save(ct);
        }
        await Save(ct);
    }

    /// Podotchet (subreport.php): [ID, Дата, Операция (Приход/Расход), Куда-организация, Сумма, Комментарии, Автор]
    /// Типы оригинала: 1 Berish — в списке «Расход», 2 Qaytarish — «Приход».
    async Task SubreportAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var orgs = (await db.FinOrgs.AsNoTracking().ToListAsync(ct)).GroupBy(x => N(x.Name)).ToDictionary(g => g.Key, g => g.Min(x => x.Id));
        var have = (await db.SubReports.Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        foreach (var r in arr.EnumerateArray())
        {
            var c = r.EnumerateArray().Select(x => x.GetString() ?? "").ToList();
            if (c.Count < 7 || !int.TryParse(c[0], out var id) || !have.Add(id)) continue;
            if (!orgs.TryGetValue(N(c[3]), out var org)) { rep.Warn($"podotchet {id}: «{c[3]}» topilmadi"); continue; }
            db.SubReports.Add(new SubReport { Id = id, Date = Date(c[1]) ?? Clock.Today, Type = c[2].Contains("Расход") ? 1 : 2, OrgId = org,   // «Расход» = Berish (выдача), «Приход» = Qaytarish — сверено с остатками оригинала
                Amount = Dec(c[4]), Comment = Null(c[5]), AuthorId = Person(c[6]) ?? 0, CreatedAt = (Date(c[1]) ?? Clock.Today).ToDateTime(TimeOnly.MinValue) });
            rep.Add("subreport");
        }
        await Save(ct);
    }

    async Task ViolaAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var have = (await db.Violations.Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        foreach (var v in arr.EnumerateArray())
        {
            var t = Regex.Replace(v.GetString() ?? "", @"\s+", " ");
            var idm = Regex.Match(t, @"\(id:\s*(\d+)\)");
            if (!idm.Success) continue;
            var id = int.Parse(idm.Groups[1].Value);
            if (!have.Add(id)) continue;
            string F(string k, string next) => Regex.Match(t, k + @":\s*(.*?)\s*(?:" + next + "|$)").Groups[1].Value.Trim();
            var violator = Person(F("Qoida buzarchi", "Zaveduyushiy:|Muallif:"));
            var author = Person(F("Muallif", "Kurator:|Administratsiya:|Tushuntirish:"));
            if (violator == null) { rep.Warn($"qoidabuzarlik {id}: xodim topilmadi"); continue; }
            var text = t[..idm.Index].Trim();
            var expl = F("Tushuntirish", "Xulosa:"); var concl = F("Xulosa", "$^");
            if (expl.Length > 0) text += "\nTushuntirish: " + expl;
            if (concl.Length > 0) text += "\nXulosa: " + concl;
            db.Violations.Add(new Violation { Id = id, ViolatorId = violator.Value, AuthorId = author ?? 0, Date = Date(F("Sana", "Qoida")) ?? Clock.Today, Text = text, CreatedAt = Clock.Now });
            rep.Add("viola");
        }
        await Save(ct);
    }

    async Task StaffLogAsync(JsonElement arr, Report rep, CancellationToken ct)
    {
        var days = arr.EnumerateArray().Select(r => r[0].GetString()).Distinct().Select(d => Date(d!)).Where(d => d != null).Select(d => d!.Value.ToDateTime(TimeOnly.MinValue)).ToList();
        if (days.Count == 0) return;
        var min = days.Min(); var max = days.Max().AddDays(1);
        // заменяем перенесённые дни (без координат — это записи бота, отметки сайта сохраняются)
        await db.StaffLogs.Where(x => x.Time >= min && x.Time < max && x.Lat == null).ExecuteDeleteAsync(ct);
        int n = 0;
        foreach (var r in arr.EnumerateArray())
        {
            var c = r.EnumerateArray().Select(x => x.GetString() ?? "").ToList();
            if (c.Count < 5) continue;
            var staff = Person(c[1]);
            if (staff == null) { rep.Add("staff_log.skip"); continue; }
            if (Date(c[0]) is not DateOnly d || !TimeOnly.TryParse(c[4], Inv, out var tm)) continue;
            db.StaffLogs.Add(new StaffLog { StaffId = staff.Value, Action = c[2].Contains("Ketdi") ? 2 : 1, BranchId = BranchByName(c[3]), Time = d.ToDateTime(tm) });
            rep.Add("staff_log");
            if (++n % 5000 == 0) await Save(ct);
        }
        await Save(ct);
    }

    async Task AnnouncementAsync(JsonElement arr, string scope, Report rep, CancellationToken ct)
    {
        string? text = null, ru = null, uz = null;
        foreach (var e in arr.EnumerateArray())
        {
            if (e.TryGetProperty("value", out var v) && v.GetString()?.Trim() is { Length: > 0 } s)
            {
                var nm = e.TryGetProperty("name", out var nn) ? nn.GetString() : null;
                if (nm == "text_ru") ru = s; else if (nm == "text_uz") uz = s;
                if (nm == "text_lat" || text == null) text = s;   // O'zb — основной язык сайта
            }
            if (e.TryGetProperty("marquee", out var m) && m.GetString() is { Length: > 0 } s2) text ??= s2;
        }
        if (text == null) return;
        var a = await db.Announcements.FirstOrDefaultAsync(x => x.Scope == scope, ct);
        if (a == null) db.Announcements.Add(new Announcement { Scope = scope, Text = text, TextRu = ru, TextUz = uz, UpdatedAt = DateTime.UtcNow });
        else { a.Text = text; a.TextRu = ru; a.TextUz = uz; a.UpdatedAt = DateTime.UtcNow; }
        db.ChangeTracker.DetectChanges();
        await db.SaveChangesAsync(ct);
        rep.Add("e'lon." + scope);
    }

    /// После вставки с явными ID — сдвигаем последовательности, чтобы новые записи не конфликтовали
    async Task ResetSequencesAsync(CancellationToken ct)
    {
        foreach (var t in new[] { "Tasks", "TaskMessages", "Zayavkas", "Projects", "FinOrders", "FinRequests", "SubReports", "Violations", "StaffLogs", "ClientAccess" })
            await db.Database.ExecuteSqlRawAsync(
                $"SELECT setval(pg_get_serial_sequence('\"{t}\"','Id'), GREATEST(COALESCE((SELECT MAX(\"Id\") FROM \"{t}\"), 0), 1))", ct);
    }
}
