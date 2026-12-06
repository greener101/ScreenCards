using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace ScreenCards;

internal static class UpdateBootstrapper
{
    private const string ApplyArgument = "--apply-update";
    private const string CleanupArgument = "--cleanup-update";

    internal static bool TryHandle(string[] arguments)
    {
        if (arguments.Length >= 3 && arguments[0].Equals(ApplyArgument, StringComparison.OrdinalIgnoreCase))
        {
            ApplyUpdate(arguments);
            return true;
        }

        if (arguments.Length >= 2 && arguments[0].Equals(CleanupArgument, StringComparison.OrdinalIgnoreCase))
            _ = Task.Run(() => CleanupDownloadedUpdateAsync(arguments[1]));
        return false;
    }

    internal static void BeginInstall(string downloadedExecutable)
    {
        var targetExecutable = Environment.ProcessPath
                               ?? throw new InvalidOperationException("Could not determine the current executable path.");
        var start = new ProcessStartInfo(downloadedExecutable)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(downloadedExecutable)!
        };
        start.ArgumentList.Add(ApplyArgument);
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        start.ArgumentList.Add(targetExecutable);
        _ = Process.Start(start) ?? throw new InvalidOperationException("Could not start the update installer.");
        Application.Current.Shutdown();
    }

    private static void ApplyUpdate(string[] arguments)
    {
        try
        {
            if (!int.TryParse(arguments[1], out var processId)) throw new InvalidOperationException("Invalid update process identifier.");
            var targetExecutable = Path.GetFullPath(arguments[2]);
            var sourceExecutable = Environment.ProcessPath
                                   ?? throw new InvalidOperationException("Could not determine the update source path.");
            try { Process.GetProcessById(processId).WaitForExit(60000); }
            catch (ArgumentException) { }

            Exception? lastError = null;
            for (var attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    File.Copy(sourceExecutable, targetExecutable, true);
                    lastError = null;
                    break;
                }
                catch (IOException ex)
                {
                    lastError = ex;
                    Thread.Sleep(500);
                }
            }
            if (lastError != null) throw lastError;

            var restart = new ProcessStartInfo(targetExecutable) { UseShellExecute = true };
            restart.ArgumentList.Add(CleanupArgument);
            restart.ArgumentList.Add(sourceExecutable);
            Process.Start(restart);
        }
        catch (Exception ex)
        {
            WriteUpdateError(ex);
        }
    }

    private static async Task CleanupDownloadedUpdateAsync(string sourceExecutable)
    {
        for (var attempt = 0; attempt < 30; attempt++)
        {
            try
            {
                if (File.Exists(sourceExecutable)) File.Delete(sourceExecutable);
                var directory = Path.GetDirectoryName(sourceExecutable);
                if (directory != null && Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                    Directory.Delete(directory);
                return;
            }
            catch (IOException) { await Task.Delay(500); }
            catch (UnauthorizedAccessException) { await Task.Delay(500); }
        }
    }

    private static void WriteUpdateError(Exception exception)
    {
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenCards");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "update-error.log"), $"{DateTimeOffset.Now:O}\n{exception}");
        }
        catch { }
    }
}
