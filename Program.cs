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
	private static string ProgramsDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
	private static string Folder;
	private static readonly string LFolder = Path.Combine(ProgramsDir, "Matteuxxxx", "ScrotoLauncher");
	private static readonly string fallback = Path.Combine(ProgramsDir, "Programs", "Matteuxxxx", "scroto");

	private static HttpClient CreateClient()
	{
		var client = new HttpClient();
		client.DefaultRequestHeaders.UserAgent.ParseAdd("dotnet-version-checker");
		return client;
	}
	
	private static string GetInstallFolder()
	{
		Directory.CreateDirectory(LFolder);
		if (File.Exists(Path.Combine(LFolder, "path.txt")) && string.IsNullOrWhiteSpace(File.ReadAllText(Path.Combine(LFolder, "path.txt"))))
		{
			return File.ReadAllText(Path.Combine(LFolder, "path.txt")).Trim();
		}
		else
		{
			
			using var dialog = new FolderBrowserDialog();
			dialog.SelectedPath = fallback;
			dialog.Description = "Where do you want to install the game?";
			if (dialog.ShowDialog() == DialogResult.OK)
			{
				string chosen = dialog.SelectedPath;
				
				File.WriteAllText(Path.Combine(LFolder, "path.txt"), chosen.Trim());
				return chosen;
			}
			else return fallback;
		}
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
			await using var input = await response.Content.ReadAsStreamAsync();

			var buffer = new byte[81920];
			long done = 0;
			int read;
			int width = 20;
			long? total = response.Content.Headers.ContentLength;
			while ((read = await input.ReadAsync(buffer)) > 0)
			{
				await file.WriteAsync(buffer.AsMemory(0, read));
				done += read;
				long doncent = done * 100 / total.Value;
				long undoncent = 100 - doncent;

				int filled = Math.Clamp((int)(doncent * width / 100), 0, width);
				int empty = Math.Clamp((int)(undoncent * width / 100), 0, width - filled);

				Console.Write($"\r {doncent}% [{new string('#', filled)}{new string('-', empty)}]");
			}
			Console.WriteLine();
		}

		File.Move(tmp, final, overwrite: true);
	}

	private static async Task UpdateAsync()
	{
		Directory.CreateDirectory(Folder);
		var (latest, assets) = await GetLatestReleaseAsync("Matteuxxxx", "scroto");

		string versionPath = Path.Combine(Folder, "version.txt");
		string? current = File.Exists(versionPath) ? File.ReadAllText(versionPath).Trim() : null;

		if (!File.Exists(Path.Combine(Folder, "steam_api64.dll")) ||
			!File.Exists(Path.Combine(Folder, "steam_appid.txt")))
		{
			await DownloadAsync(assets, "base.zip");
			ZipFile.ExtractToDirectory(Path.Combine(Folder, "base.zip"), Folder, overwriteFiles: true);
			File.Delete(Path.Combine(Folder, "base.zip"));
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

	[STAThread]
	public static void Main()
	{
		Folder = GetInstallFolder();
		try
		{
			UpdateAsync().GetAwaiter().GetResult();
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