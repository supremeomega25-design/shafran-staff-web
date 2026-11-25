using Microsoft.AspNetCore.Mvc;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// migrate.php — перенос данных со старого сайта (файл shafran_migrate.json). Уровень ≤ 2.
/// Файл можно загрузить формой или положить в папку migrate/ рядом с сайтом.
public class MigrateModel(AppDb db, UserCtx u, Migrator mig, IWebHostEnvironment env, ILogger<MigrateModel> log) : AppPage(db, u)
{
    public Migrator.Report? Report { get; set; }
    public string? Error { get; set; }
    public List<FileInfo> Files { get; set; } = new();

    string Dir => Path.Combine(env.ContentRootPath, "migrate");

    void LoadFiles()
    {
        Directory.CreateDirectory(Dir);
        Files = new DirectoryInfo(Dir).GetFiles("*.json").OrderByDescending(x => x.LastWriteTime).ToList();
    }

    public IActionResult OnGet()
    {
        if (!U.IsAdmin) return Denied();
        LoadFiles();
        return Page();
    }

    /// Можно выбрать сразу все части (shafran_migrate_1…5.json) — они обрабатываются по порядку имени.
    /// name = "*" — все .json из папки migrate/.
    public async Task<IActionResult> OnPostAsync(List<IFormFile>? files, string? name, CancellationToken ct)
    {
        if (!U.IsAdmin) return Denied();
        LoadFiles();
        var inputs = new List<(string Name, Func<Stream> Open)>();
        foreach (var f in (files ?? new()).Where(f => f.Length > 0)) { var ff = f; inputs.Add((ff.FileName, () => ff.OpenReadStream())); }
        if (inputs.Count == 0 && name == "*") inputs.AddRange(Files.Select(fi => (fi.Name, (Func<Stream>)(() => fi.OpenRead()))));
        else if (inputs.Count == 0 && Files.FirstOrDefault(f => f.Name == Path.GetFileName(name ?? "")) is { } one) inputs.Add((one.Name, () => one.OpenRead()));
        if (inputs.Count == 0) { Error = "Fayl tanlanmadi"; return Page(); }
        Report = new Migrator.Report();
        foreach (var (n, open) in inputs.OrderBy(x => x.Name, StringComparer.Ordinal))
        {
            try
            {
                log.LogInformation("Migrate: {File} ({By})", n, Me.Login);
                await using var s = open();
                var r = await mig.RunAsync(s, ct);
                foreach (var kv in r.Counts) Report.Add(kv.Key, kv.Value);
                foreach (var w in r.Warnings) Report.Warn(n + ": " + w);
                Done.Add(n);
            }
            catch (Exception ex) { log.LogError(ex, "Migrate failed: {File}", n); Error = (Error == null ? "" : Error + "; ") + n + ": " + ex.Message; }
        }
        return Page();
    }

    public List<string> Done { get; } = new();
}
