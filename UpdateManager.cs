using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace ScreenCards;

internal sealed record ReleaseAsset(string Name, Uri DownloadUrl, long Size, string Digest);

internal sealed record UpdateRelease(
    string Tag,
    string Name,
    string Notes,
    Uri PageUrl,
    bool IsPrerelease,
    ReleaseVersion Version,
    ReleaseAsset Asset);

internal readonly record struct ReleaseVersion(Version Number, int Build, bool IsPrerelease) : IComparable<ReleaseVersion>
{
    internal static ReleaseVersion Current => Parse(AppVersion.Technical, AppVersion.Build > 0 ? AppVersion.Build : 0);

    internal static ReleaseVersion Parse(string value, int fallbackBuild = 0)
    {
        var normalized = value.Trim().TrimStart('v', 'V');
        var parts = normalized.Split('-', 2, StringSplitOptions.TrimEntries);
        if (!Version.TryParse(parts[0], out var number))
            throw new FormatException($"Unsupported release version: {value}");

        var prerelease = parts.Length > 1;
        var build = fallbackBuild;
        if (prerelease)
        {
            var tokens = parts[1].Split(['.', '-', '+'], StringSplitOptions.RemoveEmptyEntries);
            for (var i = tokens.Length - 1; i >= 0; i--)
            {
                if (int.TryParse(tokens[i].TrimStart('b', 'B'), out var parsed))
                {
                    build = parsed;
                    break;
                }
            }
        }
        return new ReleaseVersion(number, build, prerelease);
    }

    public int CompareTo(ReleaseVersion other)
    {
        var versionComparison = Number.CompareTo(other.Number);
        if (versionComparison != 0) return versionComparison;
        if (IsPrerelease != other.IsPrerelease) return IsPrerelease ? -1 : 1;
        return Build.CompareTo(other.Build);
    }
}

internal static class UpdateManager
{
    private static readonly HttpClient Client = CreateClient();

    internal static async Task CheckAndOfferAsync(
        AppSettings settings,
        bool manual,
        string? repositoryOverride = null,
        string? channelOverride = null,
        Window? owner = null,
        CancellationToken cancellationToken = default)
    {
        var repository = (repositoryOverride ?? settings.GitHubRepository).Trim();
        var channel = (channelOverride ?? settings.UpdateChannel).Trim();
        try
        {
            var release = await FindLatestAsync(repository, channel, cancellationToken);
            if (release == null)
            {
                if (manual) Show(owner,
                    "No compatible release was found. The release must contain the versioned ScreenCards executable.",
                    "ScreenCards Updates", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (release.Version.CompareTo(ReleaseVersion.Current) <= 0)
            {
                if (manual) Show(owner, "You already have the latest available version.", "ScreenCards Updates", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!manual && settings.SkippedUpdateVersion.Equals(release.Tag, StringComparison.OrdinalIgnoreCase)) return;

            var channelLabel = release.IsPrerelease ? "Beta" : "Stable";
            var answer = Show(owner,
                $"A new {channelLabel} release is available.\n\n{release.Name}\n{release.Tag}\n\nDownload, verify and install it now?",
                "ScreenCards Update", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (answer != MessageBoxResult.Yes)
            {
                if (!manual)
                {
                    var skip = Show(owner, $"Skip {release.Tag} and stop offering this version?", "ScreenCards Update",
                        MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (skip == MessageBoxResult.Yes)
                    {
                        settings.SkippedUpdateVersion = release.Tag;
                        settings.Save();
                    }
                }
                return;
            }

            var downloadedFile = await DownloadAndVerifyAsync(release, cancellationToken);
            UpdateBootstrapper.BeginInstall(downloadedFile);
        }
        catch (OperationCanceledException)
        {
            if (manual) Show(owner, "The update check was cancelled.", "ScreenCards Updates", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            if (manual)
                Show(owner, ex.Message, "Could not check for updates", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    internal static async Task<UpdateRelease?> FindLatestAsync(string repository, string channel, CancellationToken cancellationToken)
    {
        ValidateRepository(repository);
        using var response = await Client.GetAsync($"https://api.github.com/repos/{repository}/releases?per_page=30", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException($"GitHub repository '{repository}' was not found or has no public access.");
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        UpdateRelease? latest = null;
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.GetProperty("draft").GetBoolean()) continue;
            var prerelease = release.GetProperty("prerelease").GetBoolean();
            if (channel.Equals("Stable", StringComparison.OrdinalIgnoreCase) && prerelease) continue;

            var tag = release.GetProperty("tag_name").GetString() ?? string.Empty;
            ReleaseVersion parsed;
            try { parsed = ReleaseVersion.Parse(tag); }
            catch (FormatException) { continue; }

            ReleaseAsset? selectedAsset = null;
            var expectedAssetName = $"ScreenCards_{tag.TrimStart('v', 'V')}.exe";
            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? string.Empty;
                if (!name.Equals(expectedAssetName, StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals("ScreenCards.exe", StringComparison.OrdinalIgnoreCase)) continue;
                var url = asset.GetProperty("browser_download_url").GetString();
                var digest = asset.TryGetProperty("digest", out var digestElement) ? digestElement.GetString() : null;
                if (url == null || digest == null) continue;
                selectedAsset = new ReleaseAsset(name, new Uri(url), asset.GetProperty("size").GetInt64(), digest);
                break;
            }
            if (selectedAsset == null) continue;

            var candidate = new UpdateRelease(
                tag,
                release.GetProperty("name").GetString() ?? tag,
                release.GetProperty("body").GetString() ?? string.Empty,
                new Uri(release.GetProperty("html_url").GetString()!),
                prerelease,
                parsed with { IsPrerelease = prerelease },
                selectedAsset);
            if (latest == null || candidate.Version.CompareTo(latest.Version) > 0) latest = candidate;
        }
        return latest;
    }

    private static async Task<string> DownloadAndVerifyAsync(UpdateRelease release, CancellationToken cancellationToken)
    {
        var expectedDigest = release.Asset.Digest;
        if (!expectedDigest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The GitHub release asset does not provide a supported SHA-256 digest.");

        var updateFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ScreenCards", "Updates", SanitizePathPart(release.Tag));
        Directory.CreateDirectory(updateFolder);
        var temporaryPath = Path.Combine(updateFolder, "ScreenCards.download");
        var finalPath = Path.Combine(updateFolder, "ScreenCards.exe");

        using var response = await Client.GetAsync(release.Asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var output = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            await input.CopyToAsync(output, cancellationToken);

        var info = new FileInfo(temporaryPath);
        if (info.Length != release.Asset.Size)
        {
            File.Delete(temporaryPath);
            throw new InvalidOperationException("The downloaded update size does not match the GitHub release asset.");
        }

        await using var verifyStream = File.OpenRead(temporaryPath);
        var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(verifyStream, cancellationToken));
        var expectedHash = expectedDigest[7..].Trim();
        if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(temporaryPath);
            throw new InvalidOperationException("The downloaded update failed SHA-256 verification and was deleted.");
        }

        File.Move(temporaryPath, finalPath, true);
        return finalPath;
    }

    private static void ValidateRepository(string repository)
    {
        var pieces = repository.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (pieces.Length != 2 || pieces.Any(piece => piece.Any(character => !(char.IsLetterOrDigit(character) || character is '-' or '_' or '.'))))
            throw new InvalidOperationException("Enter the GitHub repository as owner/repository.");
    }

    private static string SanitizePathPart(string value) => string.Concat(value.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));

    private static MessageBoxResult Show(Window? owner, string text, string title, MessageBoxButton buttons, MessageBoxImage image) =>
        owner != null && owner.IsVisible ? MessageBox.Show(owner, text, title, buttons, image) : MessageBox.Show(text, title, buttons, image);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"ScreenCards/{AppVersion.Number}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        return client;
    }
}
