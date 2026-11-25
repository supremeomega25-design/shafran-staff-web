using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Api;
using Shafran.Web.Data;
using Shafran.Web.Services;

// timestamp without time zone, все даты — время Ташкента (как в PHP/MySQL-оригинале)
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

// числа в формах и XML приходят с точкой — не зависим от локали сервера
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = System.Globalization.CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

// ---- логи: консоль + файл logs/shafran-YYYYMMDD.log (страница /logs.php) ----
var logDir = builder.Configuration["Logs:Dir"] ?? "logs";
if (!Path.IsPathRooted(logDir)) logDir = Path.Combine(builder.Environment.ContentRootPath, logDir);
var fileLogs = new FileLoggerProvider(logDir);
builder.Logging.AddProvider(fileLogs);
builder.Services.AddSingleton(fileLogs);

builder.Services.AddDbContext<AppDb>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Db")));
builder.Services.AddScoped<UserCtx>();
builder.Services.AddScoped<XmlImporter>();
builder.Services.AddScoped<Reports>();
builder.Services.AddScoped<InboxService>();
builder.Services.AddScoped<Attendance>();
builder.Services.AddScoped<Migrator>();

// большие XML (RASHOD ~250 тыс. строк)
const long maxUpload = 512L * 1024 * 1024;
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = maxUpload);
builder.Services.Configure<KestrelServerOptions>(o => o.Limits.MaxRequestBodySize = maxUpload);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/login.php";
        o.LogoutPath = "/logout.php";
        o.AccessDeniedPath = "/login.php";
        o.ExpireTimeSpan = TimeSpan.FromDays(30);
        o.SlidingExpiration = true;
        // для /api отдаём 401, а не редирект на логин
        o.Events.OnRedirectToLogin = ctx =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.StatusCode = 401;
            else ctx.Response.Redirect(ctx.RedirectUri);
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization(o =>
    o.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddRazorPages(o =>
{
    o.Conventions.AllowAnonymousToPage("/Login");
    // client.php принимает XML от внешнего сервера по ключу (см. Client.cshtml.cs)
    o.Conventions.AllowAnonymousToPage("/Client");
});

var app = builder.Build();
var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Shafran.Web.Startup");

// строка подключения без пароля — чтобы в логе было видно, куда подключаемся
var csb = new System.Data.Common.DbConnectionStringBuilder { ConnectionString = app.Configuration.GetConnectionString("Db") ?? "" };
foreach (var k in new[] { "Password", "password", "Pwd" }) if (csb.ContainsKey(k)) csb[k] = "***";
log.LogInformation("Start: env={Env}, .NET {Ver}, content={Root}, logs={Logs}", app.Environment.EnvironmentName,
    Environment.Version, app.Environment.ContentRootPath, logDir);
log.LogInformation("DB: {Conn}", csb.ConnectionString);

try
{
    using var scope = app.Services.CreateScope();
    await Seed.RunAsync(scope.ServiceProvider.GetRequiredService<AppDb>(), app.Configuration, log);
    log.LogInformation("DB: OK (таблицы проверены, начальные данные на месте)");
}
catch (Exception ex)
{
    log.LogCritical(ex, "DB: не удалось подключиться или создать таблицы. Проверь, что PostgreSQL запущен (pg_isready) и строка ConnectionStrings:Db верна");
    await Task.Delay(500); // дать файловому логгеру дописать
    throw;
}

if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Error");

app.UseStaticFiles();

// лог каждого запроса (кроме статики): метод, адрес, статус, время, пользователь, IP; ошибки — со стеком
var reqLog = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Shafran.Web.Request");
app.Use(async (ctx, next) =>
{
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var path = ctx.Request.Path + ctx.Request.QueryString;
    try
    {
        await next();
    }
    catch (Exception ex)
    {
        reqLog.LogError(ex, "{Method} {Path} — ОШИБКА через {Ms} мс, user={User}, ip={Ip}, content-type={Ct}, size={Size}",
            ctx.Request.Method, path, sw.ElapsedMilliseconds, ctx.User.Identity?.Name ?? "-", InboxService.ClientIp(ctx),
            ctx.Request.ContentType ?? "-", ctx.Request.ContentLength?.ToString() ?? "-");
        throw;
    }
    var status = ctx.Response.StatusCode;
    var level = status >= 500 ? LogLevel.Error : status >= 400 ? LogLevel.Warning : LogLevel.Information;
    reqLog.Log(level, "{Method} {Path} → {Status} за {Ms} мс, user={User}, ip={Ip}{Extra}",
        ctx.Request.Method, path, status, sw.ElapsedMilliseconds, ctx.User.Identity?.Name ?? "-", InboxService.ClientIp(ctx),
        HttpMethods.IsGet(ctx.Request.Method) ? "" : $", content-type={ctx.Request.ContentType ?? "-"}, size={ctx.Request.ContentLength?.ToString() ?? "-"}, ua={ctx.Request.Headers.UserAgent}");
});
// тело POST буферизуем, чтобы приёмник (InboxService) мог сохранить его целиком даже после разбора формы
app.Use((ctx, next) =>
{
    if (!HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method))
        ctx.Request.EnableBuffering(bufferThreshold: 1024 * 1024, bufferLimit: maxUpload);
    return next();
});
app.UseRouting();
app.UseAuthentication();
// POST без входа на страницы сайта (кроме client.php — он принимает сам) тоже сохраняем в приёмник:
// так видно, куда и в каком виде стучится аптечная программа. Обычная обработка запроса продолжается.
app.Use(async (ctx, next) =>
{
    var page = ctx.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.RazorPages.PageActionDescriptor>()?.ViewEnginePath;
    var isBrowser = ctx.Request.Headers.UserAgent.ToString().Contains("Mozilla", StringComparison.OrdinalIgnoreCase);
    if (page != null && page != "/Client" && !isBrowser && HttpMethods.IsPost(ctx.Request.Method) && ctx.User.Identity?.IsAuthenticated != true)
    {
        var inbox = ctx.RequestServices.GetRequiredService<InboxService>();
        if (inbox.Enabled && inbox.IpAllowed(ctx))
        {
            try
            {
                var item = await inbox.CaptureAsync(ctx, redactBody: page == "/Login");
                if (page != "/Login") await inbox.ProcessAsync(item.Id);
            }
            catch (Exception ex) { app.Logger.LogError(ex, "Inbox capture failed"); }
        }
    }
    await next();
});
app.UseUserCtx();
app.UseAuthorization();

app.MapGet("/", () => Results.Redirect("/index.php"));
app.MapRazorPages();
app.MapApi();

// Любой POST/PUT на неизвестный адрес — это, скорее всего, аптечная программа.
// Сохраняем запрос целиком и пытаемся загрузить данные (см. inbox.php).
app.MapFallback(async (HttpContext http, InboxService inbox) =>
{
    if (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method) || !inbox.Enabled)
        return Results.NotFound();
    if (!inbox.IpAllowed(http)) return Results.StatusCode(403);
    var item = await inbox.CaptureAsync(http);
    await inbox.ProcessAsync(item.Id);
    return Results.Text("OK");
}).AllowAnonymous();

app.Lifetime.ApplicationStarted.Register(() => log.LogInformation("Сайт запущен: {Urls}", string.Join(", ", app.Urls)));
app.Run();
