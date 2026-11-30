using System.IO.Compression;
using System.Text.Json;

namespace BedrockSvrLog.Helpers;

internal static class Config
{
    public static readonly bool IsLinux = OperatingSystem.IsLinux();
    public static readonly bool IsWindows = OperatingSystem.IsWindows();
    public const string DownloadFile = "bedrock-server.zip";
    public static readonly string Platform = IsLinux ? "linux" : "windows";
}

internal sealed record UpdateInfo(string DownloadUrl, string FileName);

public static class UpdateHelper
{
    private const string DownloadsJsonUrl =
        "https://raw.githubusercontent.com/kittizz/bedrock-server-downloads/main/bedrock-server-downloads.json";

    private static readonly HttpClient HttpClient = new();

    private static readonly string[] PreserveFiles =
    {
        "server.properties",
        "permissions.json",
        "whitelist.json",
        "allowlist.json"
    };

    public static async Task CheckForUpdatesAsync(string serverFolder)
    {
        if (!Config.IsLinux && !Config.IsWindows)
        {
            Console.WriteLine("Unsupported operating system.");
            return;
        }

        serverFolder = Path.GetFullPath(serverFolder);
        string tempFolder = Path.Combine(
            Path.GetTempPath(),
            "BedrockSvrLog",
            $"update-{Guid.NewGuid():N}");

        PrintWelcome(serverFolder, tempFolder);

        try
        {
            Directory.CreateDirectory(serverFolder);
            Directory.CreateDirectory(tempFolder);

            UpdateInfo? update = await GetLatestUpdateAsync();
            if (update is null)
            {
                Console.WriteLine("No update is available.");
                return;
            }

            string currentVersion = ReadInstalledVersion(serverFolder);
            bool isFirstRun = string.IsNullOrEmpty(currentVersion);
            Console.WriteLine($"> Current version: {currentVersion}");
            Console.WriteLine($"> Latest version: {update.FileName}");

            if (!isFirstRun && currentVersion == update.FileName)
            {
                Console.WriteLine("> Update needed: False");
                Console.WriteLine(new string('-', 80));
                return;
            }

            Console.WriteLine("> Update needed: True");
            Console.WriteLine(new string('-', 80));

            string zipPath = Path.Combine(tempFolder, Config.DownloadFile);
            await DownloadFileAsync(update.DownloadUrl, zipPath);
            ExtractZip(zipPath, tempFolder);
            CopyFiles(tempFolder, serverFolder);
            if (isFirstRun)
                SetFirstRunServerProperties(serverFolder);

            StoreInstalledVersion(serverFolder, update.FileName);

            Console.WriteLine(new string('-', 80));
            Console.WriteLine("\n>> Update complete.\n");
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException or IOException or
                UnauthorizedAccessException or InvalidOperationException or
                KeyNotFoundException or ArgumentException)
        {
            Console.WriteLine($"Update failed: {exception.Message}");
        }
        finally
        {
            RemoveTempFolder(tempFolder);
        }
    }

    private static async Task<UpdateInfo?> GetLatestUpdateAsync()
    {
        string jsonText = await HttpClient.GetStringAsync(DownloadsJsonUrl);
        using JsonDocument document = JsonDocument.Parse(jsonText);

        JsonElement releaseElement = document.RootElement.GetProperty("release");
        string? latestVersion = GetLatestVersion(
            releaseElement.EnumerateObject().Select(property => property.Name));

        if (latestVersion is null)
        {
            Console.WriteLine("No valid release version found.");
            return null;
        }

        if (!releaseElement.GetProperty(latestVersion).TryGetProperty(Config.Platform, out JsonElement platformElement))
        {
            Console.WriteLine($"No {Config.Platform} download was found for version {latestVersion}.");
            return null;
        }

        string? downloadUrl = platformElement.GetProperty("url").GetString();
        if (string.IsNullOrWhiteSpace(downloadUrl))
        {
            Console.WriteLine("Link not found.");
            return null;
        }

        string fileName = downloadUrl.Split('/')[^1];
        if (string.IsNullOrWhiteSpace(fileName))
        {
            Console.WriteLine("Could not determine the downloaded server version.");
            return null;
        }

        return new UpdateInfo(downloadUrl, fileName);
    }

    private static string? GetLatestVersion(IEnumerable<string> versions)
    {
        string? latestVersion = null;

        foreach (string version in versions)
        {
            if (string.IsNullOrWhiteSpace(version))
                continue;

            if (latestVersion is null || CompareVersionStrings(version, latestVersion) > 0)
                latestVersion = version;
        }

        return latestVersion;
    }

    private static int CompareVersionStrings(string left, string right)
    {
        int[] leftParts = ExtractNumericParts(left);
        int[] rightParts = ExtractNumericParts(right);
        int length = Math.Max(leftParts.Length, rightParts.Length);

        for (int index = 0; index < length; index++)
        {
            int leftPart = index < leftParts.Length ? leftParts[index] : 0;
            int rightPart = index < rightParts.Length ? rightParts[index] : 0;

            if (leftPart != rightPart)
                return leftPart.CompareTo(rightPart);
        }

        return 0;
    }

    private static int[] ExtractNumericParts(string version)
    {
        return version
            .Split('.', StringSplitOptions.RemoveEmptyEntries)
            .Select(part =>
            {
                string digits = new string(part.TakeWhile(char.IsDigit).ToArray());
                return int.TryParse(digits, out int number) ? number : 0;
            })
            .ToArray();
    }

    private static async Task DownloadFileAsync(string url, string savePath)
    {
        Console.WriteLine("> Downloading update...");
        using HttpResponseMessage response =
            await HttpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();

        await using Stream contentStream = await response.Content.ReadAsStreamAsync();
        await using FileStream fileStream =
            new(savePath, FileMode.Create, FileAccess.Write, FileShare.None);
        await contentStream.CopyToAsync(fileStream);
    }

    private static void ExtractZip(string zipPath, string tempFolder)
    {
        Console.WriteLine("> Extracting files...");
        ZipFile.ExtractToDirectory(zipPath, tempFolder, overwriteFiles: true);
    }

    private static void CopyFiles(string tempFolder, string serverFolder)
    {
        Console.WriteLine("> Copying files...");

        foreach (string sourceFile in Directory.EnumerateFiles(
                     tempFolder, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(sourceFile).Equals(Config.DownloadFile, StringComparison.OrdinalIgnoreCase))
                continue;

            string relativePath = Path.GetRelativePath(tempFolder, sourceFile);
            string destinationFile = Path.Combine(serverFolder, relativePath);
            if (PreserveFiles.Contains(relativePath, StringComparer.OrdinalIgnoreCase) &&
                File.Exists(destinationFile))
            {
                continue;
            }

            string? destinationDirectory = Path.GetDirectoryName(destinationFile);

            if (!string.IsNullOrEmpty(destinationDirectory))
                Directory.CreateDirectory(destinationDirectory);

            File.Copy(sourceFile, destinationFile, overwrite: true);
        }
    }

    private static void StoreInstalledVersion(string serverFolder, string fileName)
    {
        File.WriteAllText(Path.Combine(serverFolder, "version.ini"), fileName);
    }

    private static string ReadInstalledVersion(string serverFolder)
    {
        string versionFile = Path.Combine(serverFolder, "version.ini");
        if (!File.Exists(versionFile))
            return string.Empty;

        return File.ReadAllText(versionFile).Trim();
    }

    private static void SetFirstRunServerProperties(string serverFolder)
    {
        string propertiesFile = Path.Combine(serverFolder, "server.properties");
        var lines = File.Exists(propertiesFile)
            ? File.ReadAllLines(propertiesFile).ToList()
            : new List<string>();

        SetProperty(lines, "online-mode", "false");
        SetProperty(lines, "allow-list", "false");
        File.WriteAllLines(propertiesFile, lines);
    }

    private static void SetProperty(List<string> lines, string propertyName, string value)
    {
        bool found = false;
        for (int index = 0; index < lines.Count; index++)
        {
            string line = lines[index];
            int separatorIndex = line.IndexOf('=');
            if (separatorIndex < 0 ||
                !line[..separatorIndex].Trim().Equals(propertyName, StringComparison.Ordinal))
            {
                continue;
            }

            lines[index] = $"{propertyName}={value}";
            found = true;
        }

        if (!found)
            lines.Add($"{propertyName}={value}");
    }

    private static void RemoveTempFolder(string tempFolder)
    {
        if (Directory.Exists(tempFolder))
        {
            try
            {
                Directory.Delete(tempFolder, recursive: true);
                Console.WriteLine("> Removed temporary directory");
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine($"Unable to remove temporary directory: {exception.Message}");
            }
        }
    }

    private static void PrintWelcome(string serverFolder, string tempFolder)
    {
        Console.WriteLine("\n\nMinecraft Bedrock server update check");
        Console.WriteLine(new string('-', 80));
        Console.WriteLine($"Platform: {Config.Platform}");
        Console.WriteLine($"Server directory: {serverFolder}");
        Console.WriteLine($"Temporary directory: {tempFolder}");
        Console.WriteLine(new string('-', 80));
    }
}
