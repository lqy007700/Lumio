using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Lumio;

internal sealed record UpdatePackage(Version Version, string Url, long Size, string Hash);

internal static class Updates
{
    internal static readonly Version Current = Version.Parse(typeof(App).Assembly.GetName().Version!.ToString(3));
#if FULL_EDITION
    internal const string Edition = "Full";
#else
    internal const string Edition = "Lite";
#endif
    private const string Website = "https://github.com/lqy007700/Lumio/releases";
    private const string Latest = Website + "/latest/download/update.json";
    private static readonly HttpClient Client = new() { MaxResponseContentBufferSize = 1024 * 1024 };
    private static readonly string Cache = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Lumio", "Updates");

    static Updates() => Client.DefaultRequestHeaders.UserAgent.ParseAdd($"Lumio/{Current}");

    internal static bool CanUpdate
    {
        get
        {
#if BUNDLED
            return string.Equals(Path.GetFileName(Environment.ProcessPath), "Lumio.exe", StringComparison.OrdinalIgnoreCase);
#else
            return false;
#endif
        }
    }

    internal static bool Installed()
    {
        const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\{CFBE98AA-8201-48BD-9F81-F18665F351B4}_is1";
        return Registry.GetValue(key, "InstallLocation", null) is string dir &&
            string.Equals(Path.TrimEndingDirectorySeparator(dir), Path.GetDirectoryName(Environment.ProcessPath),
                StringComparison.OrdinalIgnoreCase);
    }

    internal static async Task<UpdatePackage?> CheckAsync(CancellationToken token)
    {
        var json = await Client.GetStringAsync(Latest, token).ConfigureAwait(false);
        return Parse(json, Current, Edition);
    }

    internal static UpdatePackage? Parse(string json, Version current, string edition)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var text = root.GetProperty("version").GetString();
        if (!Version.TryParse(text, out var version) || version.Build < 0 ||
            version.Revision != -1 || text != version.ToString()) throw new InvalidDataException();
        if (version <= current) return null;
        // Only fetch known filenames under the project's stable release, never a URL from the manifest.
        string name = edition == "Lite" ? "Lumio-Lite-Setup-x64.exe" : "Lumio-Setup-x64.exe";
        if (!root.TryGetProperty(name, out var asset)) throw new InvalidDataException();
        string? hash = asset.GetProperty("sha256").GetString();
        long size = asset.GetProperty("size").GetInt64();
        if (size is <= 0 or > 268435456 || hash is not { Length: 64 } ||
            hash.AsSpan().IndexOfAnyExcept("0123456789abcdefABCDEF") >= 0)
            throw new InvalidDataException();
        return new(version, $"{Website}/download/v{version}/{name}", size, hash);
    }

    internal static async Task DownloadAndRunAsync(UpdatePackage package, bool installed,
        IProgress<int> progress, CancellationToken token)
    {
        if (!CanUpdate || package.Version <= Current) throw new InvalidOperationException();
        Directory.CreateDirectory(Cache);
        var file = Path.Combine(Cache, $"{Guid.NewGuid():N}.exe");
        try
        {
            using var response = await Client.GetAsync(package.Url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is long length && length != package.Size)
                throw new InvalidDataException();
            await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            await using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                await CopyAsync(source, output, package.Size, progress, token).ConfigureAwait(false);

            // Hold a read-only handle from verification until Windows has opened the installer.
            using var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
            await VerifyInstallerAsync(locked, package, token).ConfigureAwait(false);
            if (installed != Installed()) throw new InvalidDataException();
            token.ThrowIfCancellationRequested();
            using var installer = Process.Start(Setup(file, Path.GetDirectoryName(Environment.ProcessPath!)!, installed))
                ?? throw new InvalidOperationException();
        }
        catch
        {
            TryDelete(file);
            throw;
        }
    }

    internal static async Task CopyAsync(Stream input, Stream output, long size, IProgress<int> progress, CancellationToken token)
    {
        var buffer = new byte[65536];
        long total = 0;
        int last = -1;
        int read;
        while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > size) throw new InvalidDataException();
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            int percent = (int)(total * 100 / size);
            if (percent != last) progress.Report(last = percent);
        }
        if (total != size) throw new InvalidDataException();
    }

    internal static async Task VerifyAsync(Stream input, UpdatePackage package, CancellationToken token)
    {
        var hash = await SHA256.HashDataAsync(input, token).ConfigureAwait(false);
        if (!Convert.ToHexString(hash).Equals(package.Hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
    }

    internal static async Task VerifyInstallerAsync(FileStream input, UpdatePackage package, CancellationToken token)
    {
        if (input.Length != package.Size) throw new InvalidDataException();
        await VerifyAsync(input, package, token).ConfigureAwait(false);
        var info = FileVersionInfo.GetVersionInfo(input.Name);
        if (new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != package.Version)
            throw new InvalidDataException();
    }

    internal static ProcessStartInfo Setup(string file, string folder, bool installed) => new(file)
    {
        UseShellExecute = false,
        WorkingDirectory = Path.GetDirectoryName(file)!,
        ArgumentList = { "/SP-", "/SILENT", "/NORESTART", "/NOCLOSEAPPLICATIONS",
            installed ? "/LUMIOUPDATE=installed" : "/LUMIOUPDATE=portable", $"/DIR={folder}" }
    };

    private static void TryDelete(string file)
    {
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal static async Task CleanCacheAsync()
    {
        await Task.Delay(5000).ConfigureAwait(false);
        try
        {
            if (!Directory.Exists(Cache)) return;
            foreach (var file in Directory.EnumerateFiles(Cache, "*.exe"))
                if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out _)) TryDelete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
