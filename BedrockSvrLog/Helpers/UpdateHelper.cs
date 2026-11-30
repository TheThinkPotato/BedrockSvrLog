using System.IO.Compression;
using System.Text.Json;

namespace BedrockServerUpdater;

internal static class Config
{
    public static readonly bool IsLinux = OperatingSystem.IsLinux();
    public static readonly bool IsWindows = OperatingSystem.IsWindows();
    public const string DownloadFile = "bedrock-server.zip";
    public static readonly string TempFolder = IsLinux ? "./temp" : @".\temp";
    public static readonly string ServerFolder = IsLinux ? "./server" : @".\server";
    public static readonly string VersionFile = Path.Combine(ServerFolder, "version.ini");
    public static readonly string Platform = IsLinux ? "linux" : "windows";
}

internal sealed record UpdateInfo(string DownloadUrl, string FileName);

internal static class Program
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

    private static async Task Main()
    {
        PrintWelcome();

        if (!Config.IsLinux && !Config.IsWindows)
        {
            Console.WriteLine("Unsupported operating system.");
            return;
        }

        try
        {
            Directory.CreateDirectory(Config.ServerFolder);
            ResetTempFolder();

            UpdateInfo? update = await GetLatestUpdateAsync();
            if (update is null)
            {
                Console.WriteLine("No update is available.");
                return;
            }

            string currentVersion = ReadInstalledVersion();
            Console.WriteLine($"> Current version: {currentVersion}");
            Console.WriteLine($"> Latest version: {update.FileName}");

            if (!string.IsNullOrEmpty(currentVersion) &&
                currentVersion == update.FileName)
            {
                Console.WriteLine("> Update needed: False");
                Console.WriteLine(new string('-', 80));
                return;
            }

            Console.WriteLine("> Update needed: True");
            Console.WriteLine(new string('-', 80));

            string zipPath = Path.Combine(Config.TempFolder, Config.DownloadFile);
            await DownloadFileAsync(update.DownloadUrl, zipPath);
            ExtractZip(zipPath);
            CopyFiles();
            StoreInstalledVersion(update.FileName);
            RemoveTempFolder();

            Console.WriteLine(new string('-', 80));
            Console.WriteLine("\n>> Update complete.\n");
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Update failed: {exception.Message}");
            RemoveTempFolder();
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

    private static void ResetTempFolder()
    {
        if (Directory.Exists(Config.TempFolder))
            Directory.Delete(Config.TempFolder, recursive: true);

        Directory.CreateDirectory(Config.TempFolder);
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

    private static void ExtractZip(string zipPath)
    {
        Console.WriteLine("> Extracting files...");
        ZipFile.ExtractToDirectory(zipPath, Config.TempFolder, overwriteFiles: true);

        foreach (string fileName in PreserveFiles)
        {
            string filePath = Path.Combine(Config.TempFolder, fileName);
            if (File.Exists(filePath))
                File.Delete(filePath);
        }
    }

    private static void CopyFiles()
    {
        Console.WriteLine("> Copying files...");

        foreach (string sourceFile in Directory.EnumerateFiles(
                     Config.TempFolder, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(sourceFile).Equals(Config.DownloadFile, StringComparison.OrdinalIgnoreCase))
                continue;

            string relativePath = Path.GetRelativePath(Config.TempFolder, sourceFile);
            string destinationFile = Path.Combine(Config.ServerFolder, relativePath);
            string? destinationDirectory = Path.GetDirectoryName(destinationFile);

            if (!string.IsNullOrEmpty(destinationDirectory))
                Directory.CreateDirectory(destinationDirectory);

            File.Copy(sourceFile, destinationFile, overwrite: true);
        }
    }

    private static void StoreInstalledVersion(string fileName)
    {
        File.WriteAllText(Config.VersionFile, fileName);
    }

    private static string ReadInstalledVersion()
    {
        if (!File.Exists(Config.VersionFile))
            return string.Empty;

        return File.ReadAllText(Config.VersionFile).Trim();
    }

    private static void RemoveTempFolder()
    {
        if (Directory.Exists(Config.TempFolder))
        {
            Directory.Delete(Config.TempFolder, recursive: true);
            Console.WriteLine("> Removed temporary directory");
        }
    }

    private static void PrintWelcome()
    {
        Console.WriteLine("\n\n\tMinecraft Bedrock server updater");
        Console.WriteLine(new string('-', 80));
        Console.WriteLine($"Platform: {Config.Platform}");
        Console.WriteLine($"Server directory: {Config.ServerFolder}");
        Console.WriteLine($"Temporary directory: {Config.TempFolder}");
        Console.WriteLine(new string('-', 80));
    }
}
