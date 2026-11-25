using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Pages;
using Shafran.Web.Services;

namespace Shafran.Web.Api;

/// JSON API для будущего KMP-приложения и для внешнего сервера.
/// Авторизация: та же cookie, что у сайта (POST /api/login).
/// Внешний сервер: заголовок X-Api-Key = Upload:ImportApiKey.
public static class ApiEndpoints
{
    public record LoginReq(string Login, string Password);
    public record TaskDto(int Id, string Text, string? Performer, int PerformerId, string? Author, int AuthorId, string? Auditor,
        DateOnly Deadline, DateTime CreatedAt, int Priority, int Category, int? ZayavkaId, DateTime? ReadAt, DateTime? DoneAt, DateTime? ClosedAt);
    public record MsgReq(string Text);
    public record CheckReq(int Action, int? BranchId, double? Lat, double? Lng, double? Accuracy);

    static bool KeyOk(HttpContext http, IConfiguration cfg)
    {
        var key = cfg["Upload:ImportApiKey"];
        if (string.IsNullOrEmpty(key)) return false;
        var given = http.Request.Headers["X-Api-Key"].ToString();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(key));
    }

    public static void MapApi(this WebApplication app)
    {
        var api = app.MapGroup("/api").DisableAntiforgery();

        api.MapPost("/login", async (LoginReq r, AppDb db, HttpContext http) =>
        {
            var u = await db.Staff.FirstOrDefaultAsync(x => x.Login == r.Login.Trim() && x.IsActive);
            if (u == null || new PasswordHasher<Staff>().VerifyHashedPassword(u, u.PasswordHash, r.Password) == PasswordVerificationResult.Failed)
                return Results.Unauthorized();
            await LoginModel.SignInAsync(http, u);
            return Results.Ok(new { u.Id, u.FullName, Access = (int)u.Access });
        }).AllowAnonymous();

        api.MapGet("/me", (UserCtx u) => u.Me == null ? Results.Unauthorized()
            : Results.Ok(new { u.Me.Id, u.Me.FullName, Access = (int)u.Me.Access, u.Me.BranchId }));

        api.MapGet("/staff", async (AppDb db) =>
            await db.Staff.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.FullName)
                .Select(x => new { x.Id, x.FullName, x.Position, x.BranchId }).ToListAsync());

        api.MapGet("/branches", async (AppDb db) =>
            await db.Branches.AsNoTracking().Where(x => x.IsActive).Select(x => new { x.Id, x.Name, x.IsOffice, x.Lat, x.Lng }).ToListAsync());

        // ----- задачи (логика как на index.php) -----
        api.MapGet("/tasks", async (int? mode, int? cat, int? filtr_id, AppDb db, UserCtx u) =>
        {
            var q = db.Tasks.AsNoTracking().Where(x => x.DeletedAt == null);
            var me = u.Me!.Id;
            if (!u.IsManager) q = q.Where(x => x.AuthorId == me || x.PerformerId == me || x.AuditorId == me || x.RequesterId == me);
            var today = Clock.Today;
            q = mode switch
            {
                2 => q.Where(x => x.ClosedAt == null && x.ReadAt == null),
                3 => q.Where(x => x.ClosedAt != null),
                4 => q.Where(x => x.ClosedAt == null && x.Deadline < today),
                _ => q.Where(x => x.ClosedAt == null)
            };
            if (cat is 1 or 2) q = q.Where(x => x.Category == (TaskCategory)cat);
            if (filtr_id is > 0) q = q.Where(x => x.PerformerId == filtr_id || x.AuthorId == filtr_id || x.AuditorId == filtr_id);
            return await q.OrderByDescending(x => x.Id).Take(500).Select(x => new TaskDto(x.Id, x.Text, x.Performer!.FullName, x.PerformerId,
                x.Author!.FullName, x.AuthorId, x.Auditor!.FullName, x.Deadline, x.CreatedAt, x.Priority, (int)x.Category, x.ZayavkaId,
                x.ReadAt, x.DoneAt, x.ClosedAt)).ToListAsync();
        });

        api.MapPost("/tasks/{id:int}/{action}", async (int id, string action, AppDb db, UserCtx u) =>
        {
            var t = await db.Tasks.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null);
            if (t == null) return Results.NotFound();
            var me = u.Me!.Id;
            bool perf = t.PerformerId == me || u.IsAdmin, ctrl = u.IsAdmin || t.AuthorId == me || t.AuditorId == me;
            switch (action)
            {
                case "read" when perf: t.ReadAt ??= Clock.Now; break;
                case "done" when perf: t.ReadAt ??= Clock.Now; t.DoneAt = Clock.Now; break;
                case "confirm" when ctrl: t.DoneAt ??= Clock.Now; t.ClosedAt = Clock.Now; break;
                case "return" when ctrl: t.DoneAt = null; t.ClosedAt = null; break;
                default: return Results.StatusCode(403);
            }
            await db.SaveChangesAsync();
            return Results.Ok();
        });

        api.MapGet("/tasks/{id:int}/chat", async (int id, AppDb db, UserCtx u) =>
            await TaskAccess.GetVisibleAsync(db, u, id) == null ? Results.StatusCode(403)
                : Results.Ok(await db.TaskMessages.AsNoTracking().Where(x => x.TaskId == id).OrderBy(x => x.Id)
                    .Select(x => new { x.Id, x.AuthorId, Author = x.Author!.FullName, x.Text, x.CreatedAt }).ToListAsync()));

        api.MapPost("/tasks/{id:int}/chat", async (int id, MsgReq r, AppDb db, UserCtx u) =>
        {
            if (await TaskAccess.GetVisibleAsync(db, u, id) == null) return Results.StatusCode(403);
            if (string.IsNullOrWhiteSpace(r.Text)) return Results.BadRequest();
            db.TaskMessages.Add(new TaskMessage { TaskId = id, AuthorId = u.Me!.Id, Text = r.Text.Trim(), CreatedAt = Clock.Now });
            await db.SaveChangesAsync();
            return Results.Ok();
        });

        // ----- davomat -----
        api.MapPost("/staff_log", async (CheckReq r, Attendance att, UserCtx u, HttpContext http) =>
        {
            var res = await att.CheckAsync(u.Me!, r.Action, r.BranchId, r.Lat, r.Lng, r.Accuracy, http);
            return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
        });

        // ----- внешний сервер: импорт XML и ордера -----
        api.MapPost("/import/{type}", async (string type, HttpContext http, IConfiguration cfg, XmlImporter imp, CancellationToken ct) =>
        {
            if (!KeyOk(http, cfg)) return Results.Unauthorized();
            type = type.ToUpperInvariant().Replace(".XML", "").Replace(".XLSX", "");
            if (!XmlImporter.Types.Contains(type)) return Results.BadRequest("type?");
            var file = http.Request.HasFormContentType ? http.Request.Form.Files.FirstOrDefault() : null;
            await using var s = file?.OpenReadStream() ?? http.Request.Body;
            try { return Results.Ok(new { rows = await imp.ImportAsync(type, s, null, ct) }); }
            catch (Exception ex) { return Results.BadRequest(ex.Message); }
        }).AllowAnonymous();
    }
}
