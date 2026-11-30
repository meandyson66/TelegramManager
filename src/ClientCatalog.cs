using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace TelegramManager;

public sealed class ClientCatalog(Manager manager)
{
    static readonly Uri OfficialArchive = new("https://telegram.org/dl/desktop/win64_portable");
    const long MaxBytes = 512L * 1024 * 1024;
    string Managed => Path.Combine(manager.Root, "client");

    public string? Detect()
    {
        Func<IEnumerable<string>>[] sources =
        [
            () => [manager.Config.Client], ManagedPaths, RunningPaths,
            RegistryPaths, ShortcutPaths, CommonPaths, PortablePaths
        ];
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        foreach (var candidate in ReadCandidates(source))
        {
            try
            {
                if (!Path.IsPathFullyQualified(candidate)) continue;
                var path = Path.GetFullPath(candidate);
                if (seen.Add(path) && File.Exists(path))
                {
                    Manager.VerifyClient(path);
                    return path;
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
        }
        return null;
    }

    static IEnumerable<string> ReadCandidates(Func<IEnumerable<string>> source)
    {
        using var candidates = source().GetEnumerator();
        while (true)
        {
            try { if (!candidates.MoveNext()) break; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { break; }
            yield return candidates.Current;
        }
    }

    IEnumerable<string> ManagedPaths()
    {
        yield return manager.Config.ManagedClient;
        yield return manager.Config.PreviousManagedClient;
        yield return Path.Combine(Managed, "Telegram.exe");
    }

    static IEnumerable<string> RunningPaths()
    {
        foreach (var process in Process.GetProcessesByName("Telegram"))
        {
            string? path = null;
            using (process)
            {
                try { path = process.MainModule?.FileName; }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            if (path != null) yield return path;
        }
    }

    static IEnumerable<string> RegistryPaths()
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var app = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\Telegram.exe");
            if (app?.GetValue(null) is string registered) yield return registered.Trim('"');
            using var uninstall = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (var name in uninstall?.GetSubKeyNames() ?? [])
            {
                using var entry = uninstall!.OpenSubKey(name);
                if (entry?.GetValue("DisplayName") is not string title ||
                    !title.StartsWith("Telegram Desktop", StringComparison.OrdinalIgnoreCase)) continue;
                if (entry.GetValue("InstallLocation") is string location && !string.IsNullOrWhiteSpace(location))
                    yield return Path.Combine(location.Trim('"'), "Telegram.exe");
                if (entry.GetValue("DisplayIcon") is string icon)
                    yield return icon.EndsWith(",0", StringComparison.Ordinal) ? icon[..^2].Trim('"') : icon.Trim('"');
            }
        }
    }

    static IEnumerable<string> ShortcutPaths()
    {
        foreach (var folder in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms,
                     Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
        {
            var root = Environment.GetFolderPath(folder);
            if (!Directory.Exists(root)) continue;
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            };
            foreach (var link in Directory.EnumerateFiles(root, "*Telegram*.lnk", options))
            {
                var target = ResolveShortcut(link);
                if (target != null) yield return target;
            }
        }
    }

    static string? ResolveShortcut(string link)
    {
        object? shell = null;
        object? shortcut = null;
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return null;
            shell = Activator.CreateInstance(type);
            shortcut = ((dynamic)shell!).CreateShortcut(link);
            return (string)((dynamic)shortcut).TargetPath;
        }
        catch (COMException) { return null; }
        finally
        {
            if (shortcut != null) Marshal.ReleaseComObject(shortcut);
            if (shell != null) Marshal.ReleaseComObject(shell);
        }
    }

    static IEnumerable<string> CommonPaths()
    {
        foreach (var folder in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData,
                     Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var root = Environment.GetFolderPath(folder);
            if (root.Length == 0) continue;
            foreach (var relative in new[] { "Telegram Desktop", "Telegram", @"Programs\Telegram Desktop", @"Programs\Telegram" })
                yield return Path.Combine(root, relative, "Telegram.exe");
        }
    }

    static IEnumerable<string> PortablePaths()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = new[] { AppContext.BaseDirectory, home, Path.Combine(home, "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) }
            .Concat(DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(d => d.Name));
        foreach (var root in roots)
        {
            if (root.Length == 0) continue;
            foreach (var relative in new[] { "", "Telegram", "Telegram Desktop", @"PortableApps\TelegramDesktopPortable\App\Telegram" })
                yield return Path.Combine(root, relative, "Telegram.exe");
        }
    }

    public Task<string> StageAsync(IProgress<double?> progress, CancellationToken token) =>
        StageAsync(progress, token, new HttpClientHandler { AllowAutoRedirect = false });

    internal async Task<string> StageAsync(IProgress<double?> progress, CancellationToken token, HttpMessageHandler handler)
    {
        using var client = new HttpClient(handler);
        CheckManagedRoot();
        var stage = Path.Combine(Managed, ".download-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            var zip = Path.Combine(stage, "official.zip");
            await DownloadAsync(client, zip, progress, token);
            progress.Report(null);
            var exe = await Task.Run(() => ExtractAndVerify(zip, stage, token), token);
            File.Delete(zip);
            var version = GetVersion(exe);
            var destination = Path.Combine(Managed, version + "-" + Guid.NewGuid().ToString("N"));
            Directory.Move(stage, destination);
            return Path.Combine(destination, "Telegram.exe");
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
        }
    }

    public void Discard(string path)
    {
        var directory = Path.GetDirectoryName(path)!;
        try { Directory.Delete(directory, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static Version GetVersion(string path)
    {
        var info = FileVersionInfo.GetVersionInfo(path);
        return new(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
    }

    void CheckManagedRoot()
    {
        Directory.CreateDirectory(Managed);
        foreach (var path in new[] { manager.Root, Managed })
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("客户端目录不能是重解析点");
    }

    static async Task DownloadAsync(HttpClient client, string path, IProgress<double?> progress, CancellationToken token)
    {
        var url = OfficialArchive;
        for (int redirects = 0; redirects <= 5; redirects++)
        {
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                url = new Uri(url, response.Headers.Location ?? throw new IOException("官方下载链接缺少重定向地址"));
                if (url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort ||
                    url.Host is not ("telegram.org" or "td.telegram.org"))
                    throw new IOException("官方下载链接重定向到未经许可的站点");
                continue;
            }
            if (response.StatusCode != HttpStatusCode.OK) response.EnsureSuccessStatusCode();
            if (response.StatusCode != HttpStatusCode.OK) throw new IOException("下载服务器未返回完整文件");
            long? length = response.Content.Headers.ContentLength;
            if (length is <= 0 or > MaxBytes) throw new IOException("下载文件大小异常");
            await using var input = await response.Content.ReadAsStreamAsync(token);
            await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
            var buffer = new byte[65536];
            long received = 0;
            progress.Report(length.HasValue ? 0 : null);
            int read;
            while ((read = await input.ReadAsync(buffer, token)) != 0)
            {
                received += read;
                if (received > MaxBytes || received > length) throw new IOException("下载文件超出预期大小");
                await output.WriteAsync(buffer.AsMemory(0, read), token);
                if (length.HasValue && (received / 1048576 != (received - read) / 1048576 || received == length))
                    progress.Report(100d * received / length.Value);
            }
            if (received == 0 || (length.HasValue && length.Value != received))
                throw new IOException("下载未完成，请重试");
            return;
        }
        throw new IOException("官方下载链接重定向次数过多");
    }

    internal static string ExtractAndVerify(string zip, string stage, CancellationToken token)
    {
        using var archive = ZipFile.OpenRead(zip);
        var exe = Extract(archive, stage, "Telegram.exe", required: true, token)!;
        Manager.VerifyClient(exe);

        var widget = Extract(archive, stage, "modules/x64/TelegramWidgetHelper.exe", required: false, token);
        if (widget != null) Manager.VerifySignature(widget, microsoft: false);
        var compiler = Extract(archive, stage, "modules/x64/d3d/d3dcompiler_47.dll", required: false, token);
        if (compiler != null) Manager.VerifySignature(compiler, microsoft: true);
        return exe;
    }

    static string? Extract(ZipArchive archive, string stage, string relative, bool required, CancellationToken token)
    {
        var entry = archive.Entries.SingleOrDefault(item => item.FullName == "Telegram/" + relative);
        if (entry == null)
        {
            if (required) throw new InvalidDataException("官方压缩包缺少 " + relative);
            return null;
        }
        if (entry.Length is <= 0 or > MaxBytes) throw new InvalidDataException("客户端文件大小异常");
        var path = Path.Combine(stage, relative);
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var input = entry.Open();
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var buffer = new byte[65536];
        int read;
        while ((read = input.Read(buffer)) != 0)
        {
            token.ThrowIfCancellationRequested();
            if (output.Length + read > entry.Length) throw new InvalidDataException("客户端文件超出预期大小");
            output.Write(buffer, 0, read);
        }
        if (output.Length != entry.Length) throw new InvalidDataException("客户端文件不完整");
        return path;
    }
}
