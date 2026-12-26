using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

public static class GitHubReleaseChecker
{
	private static readonly HttpClient Http = CreateClient();
	private static readonly string Folder = AppContext.BaseDirectory;

	private static HttpClient CreateClient()
	{
		var client = new HttpClient();
		client.DefaultRequestHeaders.UserAgent.ParseAdd("dotnet-version-checker");
		return client;
	}

	public static async Task<(string Tag, Dictionary<string, string> Assets)> GetLatestReleaseAsync(string owner, string repo)
	{
		string url = $"https://api.github.com/repos/{owner}/{repo}/releases/latest";
		using HttpResponseMessage response = await Http.GetAsync(url);
		response.EnsureSuccessStatusCode();

		await using var stream = await response.Content.ReadAsStreamAsync();
		using JsonDocument doc = await JsonDocument.ParseAsync(stream);

		var assets = new Dictionary<string, string>();
		foreach (JsonElement a in doc.RootElement.GetProperty("assets").EnumerateArray())
			assets[a.GetProperty("name").GetString()!] = a.GetProperty("browser_download_url").GetString()!;

		string tag = doc.RootElement.GetProperty("tag_name").GetString()!.Trim().TrimStart('v');
		return (tag, assets);
	}

	private static async Task DownloadAsync(Dictionary<string, string> assets, string name)
	{
		Console.WriteLine($"downloading {name}...");
		string final = Path.Combine(Folder, name);
		string tmp = final + ".tmp";

		using (var response = await Http.GetAsync(assets[name], HttpCompletionOption.ResponseHeadersRead))
		{
			response.EnsureSuccessStatusCode();
			await using var file = File.Create(tmp);
			await response.Content.CopyToAsync(file);
		}

		File.Move(tmp, final, overwrite: true);
	}

	private static async Task UpdateAsync()
	{
		var (latest, assets) = await GetLatestReleaseAsync("Matteuxxxx", "scroto");

		string versionPath = Path.Combine(Folder, "version.txt");
		string? current = File.Exists(versionPath) ? File.ReadAllText(versionPath).Trim() : null;

		if (!File.Exists(Path.Combine(Folder, "steam_api64.dll")) ||
			!File.Exists(Path.Combine(Folder, "steam_appid.txt")))
		{
			await DownloadAsync(assets, "base.zip");
			ZipFile.ExtractToDirectory(Path.Combine(Folder, "base.zip"), Folder, overwriteFiles: true);
		}

		if (current != latest ||
			!File.Exists(Path.Combine(Folder, "steamtest.exe")) ||
			!File.Exists(Path.Combine(Folder, "steamtest.console.exe")))
		{
			await DownloadAsync(assets, "steamtest.exe");
			await DownloadAsync(assets, "steamtest.console.exe");
			File.WriteAllText(versionPath, latest);
		}

		Console.WriteLine($"ready: {latest}");
	}

	public static async Task Main()
	{
		try
		{
			await UpdateAsync();
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"Update failed: {ex.Message}");
		}

		string game = Path.Combine(Folder, "steamtest.exe");
		if (File.Exists(game))
		{
			Process.Start(new ProcessStartInfo(game) { WorkingDirectory = Folder });
		}
		else
		{
			Console.WriteLine("Game not installed. Press Enter to close.");
			Console.ReadLine();
		}
	}
}