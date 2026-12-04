namespace TideIsle.Platform.Logging;

/// <summary>把日志写到 %LOCALAPPDATA%\TideIsle\logs\。T-1.7 的落点。</summary>
public sealed class FileLogger
{
    private readonly object _gate = new();

    public FileLogger(string? logDirectory = null)
    {
        DirectoryPath = logDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TideIsle",
            "logs");

        Directory.CreateDirectory(DirectoryPath);
    }

    public string DirectoryPath { get; }

    public void Info(string message) => Write("INFO", message, null);

    public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private void Write(string level, string message, Exception? exception)
    {
        var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level}] {message}";
        if (exception is not null)
        {
            line += Environment.NewLine + exception;
        }

        lock (_gate)
        {
            try
            {
                File.AppendAllText(Path.Combine(DirectoryPath, $"app-{DateTimeOffset.Now:yyyyMMdd}.log"), line + Environment.NewLine);
            }
            catch (IOException)
            {
                // 日志写不进去不能再抛，否则异常处理器自己崩。
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
