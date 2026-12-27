namespace WINscreenShot.Core.Diagnostics;

/// <summary>Log técnico local. Nunca registrar conteúdo da tela, texto reconhecido ou dados detectados.</summary>
public static class Log
{
    private const long MaxBytes = 512 * 1024;
    private static readonly Lock Gate = new();
    private static string? _path;

    public static void Initialize(string folder) => _path = Path.Combine(folder, "log.txt");

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string context, Exception e) =>
        Write("ERRO", $"{context}: {e.GetType().Name} 0x{e.HResult:X8} {e.StackTrace}");

    private static void Write(string level, string message)
    {
        if (_path is null) return;
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                if (File.Exists(_path) && new FileInfo(_path).Length > MaxBytes) File.Move(_path, _path + ".1", true);
                File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
