using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace NOVORA.Service;

/// <summary>Reads public LINK Control releases over HTTPS with SHA-256 verification (no gh CLI required).</summary>
public sealed class NLServiceAppControlRepository
{
    private const string LatestReleaseApi = "https://api.github.com/repos/aroonvaldes-star/LINK-CONTROL/releases/latest";
    private const string DownloadPathPrefix = "/aroonvaldes-star/LINK-CONTROL/releases/download/";
    private static readonly Regex Tag = new(@"^v1\.4\.(\d+)$", RegexOptions.CultureInvariant);
    private static readonly HttpClient Http = CreateHttpClient();
    private NLServiceAndroidPackageInfo? _cached;

    private static HttpClient CreateHttpClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NOVORA-LINK");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    public async Task<NLAndroidPublicDownload> FindLatestDownloadAsync(CancellationToken token)
    {
        string json = await Http.GetStringAsync(LatestReleaseApi, token).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        string tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Tag.IsMatch(tag)) throw new InvalidDataException("La release no tiene una versión LINK Control válida.");
        var assets = root.GetProperty("assets").EnumerateArray().Where(asset =>
            asset.TryGetProperty("name", out var name) && name.GetString() == "LinkControl.apk").ToArray();
        if (assets.Length != 1 ||
            !assets[0].TryGetProperty("browser_download_url", out var urlProp) ||
            !Uri.TryCreate(urlProp.GetString(), UriKind.Absolute, out Uri? uri) ||
            !NLServiceAndroidDownload.IsLinkControlApkUri(uri) ||
            !uri.AbsolutePath.Contains("/" + tag + "/", StringComparison.Ordinal) ||
            !assets[0].TryGetProperty("size", out var sizeProp) ||
            !sizeProp.TryGetInt64(out long size) || size <= 0)
            throw new InvalidDataException("La release de LINK Control no contiene un APK válido.");
        bool prerelease = root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True;
        return new NLAndroidPublicDownload(tag, prerelease, uri, size);
    }

    public async Task<NLServiceAndroidPackageInfo?> FindNewerAsync(long installedOnPc,
        CancellationToken cancellationToken)
    {
        string json = await Http.GetStringAsync(LatestReleaseApi, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        string tag = (root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null)?.Trim() ?? "";
        Match match = Tag.Match(tag);
        if (!match.Success || !long.TryParse(match.Groups[1].Value, NumberStyles.None,
                CultureInfo.InvariantCulture, out long code) || code <= installedOnPc)
            return null;
        if (_cached?.VersionCode == code) return _cached;

        Uri apkUri = ResolveReleaseAssetUri(root, tag, "LinkControl.apk");
        Uri descriptorUri = ResolveReleaseAssetUri(root, tag, "NLAndroidRelease.json");

        string rootDir = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "NOVORA-LINK", "AppControlUpdates");
        Directory.CreateDirectory(rootDir);
        string directory = Path.Combine(rootDir, tag);
        Directory.CreateDirectory(directory);

        // Reutilizar el paquete cacheado por {tag} si ya existe y pasa la validación SHA-256.
        try
        {
            NLServiceAndroidPackageInfo existing = await Task.Run(
                () => NLServiceAndroidPackage.Load(directory), cancellationToken).ConfigureAwait(false);
            if (existing.VersionCode == code && existing.VersionName == "1.4." + code)
            {
                _cached = existing;
                return existing;
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
        }

        await DownloadFileAsync(descriptorUri, Path.Combine(directory, "NLAndroidRelease.json"), cancellationToken).ConfigureAwait(false);
        await DownloadFileAsync(apkUri, Path.Combine(directory, "LinkControl.apk"), cancellationToken).ConfigureAwait(false);

        NLServiceAndroidPackageInfo package = await Task.Run(
            () => NLServiceAndroidPackage.Load(directory), cancellationToken).ConfigureAwait(false);
        if (package.VersionCode != code || package.VersionName != "1.4." + code)
            throw new InvalidDataException("La release de LINK Control no coincide con su descriptor.");
        _cached = package;
        return package;
    }

    private static Uri ResolveReleaseAssetUri(JsonElement root, string tag, string fileName)
    {
        var assets = root.GetProperty("assets").EnumerateArray().Where(asset =>
            asset.TryGetProperty("name", out var name) && name.GetString() == fileName).ToArray();
        if (assets.Length != 1 ||
            !assets[0].TryGetProperty("browser_download_url", out var urlProp) ||
            !Uri.TryCreate(urlProp.GetString(), UriKind.Absolute, out Uri? uri) ||
            !IsAllowedAssetUri(uri, tag, fileName))
            throw new InvalidDataException($"La release de LINK Control no contiene un recurso válido: {fileName}.");
        return uri;
    }

    private static bool IsAllowedAssetUri(Uri uri, string tag, string fileName) =>
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
        uri.Port == 443 &&
        string.IsNullOrEmpty(uri.UserInfo) &&
        string.IsNullOrEmpty(uri.Query) &&
        string.IsNullOrEmpty(uri.Fragment) &&
        uri.AbsoluteUri.Length <= 2048 &&
        uri.AbsolutePath.Equals(DownloadPathPrefix + tag + "/" + fileName, StringComparison.Ordinal);

    private static async Task DownloadFileAsync(Uri uri, string destinationPath, CancellationToken token)
    {
        string tempPath = destinationPath + ".tmp";
        using HttpResponseMessage response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using (Stream remote = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
        await using (var local = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await remote.CopyToAsync(local, token).ConfigureAwait(false);
        }
        File.Move(tempPath, destinationPath, overwrite: true);
    }
}
