using Microsoft.AspNetCore.Mvc;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// logs.php — просмотр логов сайта (только админ). ?day=yyyyMMdd&level=WRN|ERR&q=текст&n=строк
public class LogsModel(AppDb db, UserCtx u, FileLoggerProvider logs) : AppPage(db, u)
{
    public List<string> Days { get; set; } = new();
    public string Day { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string Level { get; set; } = "";
    public string? Q { get; set; }
    public int N { get; set; } = 300;
    public bool Auto { get; set; }
    public List<string> Lines { get; set; } = new();

    string PathOf(string day) => Path.Combine(logs.Dir, $"shafran-{day}.log");

    public IActionResult OnGet(string? day, string? level, string? q, int? n, string? auto)
    {
        if (!U.IsAdmin) return Denied();
        Days = Directory.GetFiles(logs.Dir, "shafran-*.log").Select(f => Path.GetFileNameWithoutExtension(f)["shafran-".Length..])
            .OrderByDescending(x => x).ToList();
        Day = day != null && Days.Contains(day) ? day : Days.FirstOrDefault() ?? Clock.Now.ToString("yyyyMMdd");
        Level = level is "WRN" or "ERR" ? level : "";
        Q = q; N = n is 1000 or 5000 ? n.Value : 300; Auto = auto == "1";
        FilePath = PathOf(Day);
        if (!System.IO.File.Exists(FilePath)) return Page();

        // читаем с общим доступом: файл в это время дописывается
        using var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        var all = new List<string>();
        string? line; bool keepStack = false;
        while ((line = sr.ReadLine()) != null)
        {
            var isEntry = line.Length > 24 && char.IsDigit(line[0]) && line[4] == '-';
            if (isEntry)
            {
                var ok = Level switch
                {
                    "ERR" => line.Contains(" ERR ") || line.Contains(" CRT "),
                    "WRN" => line.Contains(" ERR ") || line.Contains(" CRT ") || line.Contains(" WRN "),
                    _ => true
                };
                if (ok && !string.IsNullOrEmpty(Q)) ok = line.Contains(Q, StringComparison.OrdinalIgnoreCase);
                keepStack = ok;
                if (ok) all.Add(line);
            }
            else if (keepStack) all.Add(line); // стек исключения под записью
        }
        Lines = all.Count > N ? all.Skip(all.Count - N).ToList() : all;
        return Page();
    }

    public IActionResult OnGetDownload(string day)
    {
        if (!U.IsAdmin) return Denied();
        var f = PathOf(day);
        if (day.Any(c => !char.IsDigit(c)) || !System.IO.File.Exists(f)) return NotFound();
        var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return File(fs, "text/plain; charset=utf-8", Path.GetFileName(f));
    }
}
