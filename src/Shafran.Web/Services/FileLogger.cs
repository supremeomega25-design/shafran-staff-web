using System.Collections.Concurrent;
using System.Text;

namespace Shafran.Web.Services;

/// Простой файловый логгер без внешних пакетов: logs/shafran-YYYYMMDD.log (по дням, время Ташкента).
/// Запись идёт в фоне через очередь, чтобы не тормозить запросы.
public sealed class FileLoggerProvider : ILoggerProvider
{
    readonly string _dir;
    readonly BlockingCollection<string> _queue = new(new ConcurrentQueue<string>(), 100_000);
    readonly Thread _writer;

    public string Dir => _dir;

    public FileLoggerProvider(string dir)
    {
        _dir = dir;
        Directory.CreateDirectory(_dir);
        _writer = new Thread(WriteLoop) { IsBackground = true, Name = "FileLogger" };
        _writer.Start();
    }

    public string TodayFile => Path.Combine(_dir, $"shafran-{Clock.Now:yyyyMMdd}.log");

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    internal void Enqueue(string line) => _queue.TryAdd(line);

    void WriteLoop()
    {
        foreach (var line in _queue.GetConsumingEnumerable())
        {
            try { File.AppendAllText(TodayFile, line, Encoding.UTF8); }
            catch { /* диск недоступен — не роняем приложение */ }
        }
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        _writer.Join(TimeSpan.FromSeconds(2));
    }

    sealed class FileLogger(FileLoggerProvider p, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) =>
            logLevel != LogLevel.None &&
            (logLevel >= LogLevel.Warning || category.StartsWith("Shafran") || category.StartsWith("Microsoft.Hosting.Lifetime"));

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var lvl = logLevel switch
            {
                LogLevel.Trace => "TRC", LogLevel.Debug => "DBG", LogLevel.Information => "INF",
                LogLevel.Warning => "WRN", LogLevel.Error => "ERR", _ => "CRT"
            };
            var cat = category.StartsWith("Shafran.Web.") ? category["Shafran.Web.".Length..] : category;
            var sb = new StringBuilder();
            sb.Append(Clock.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append(' ').Append(lvl).Append(' ')
              .Append('[').Append(cat).Append("] ").Append(formatter(state, exception)).AppendLine();
            if (exception != null) sb.AppendLine(exception.ToString());
            p.Enqueue(sb.ToString());
        }
    }
}
