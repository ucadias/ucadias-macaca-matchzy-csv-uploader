using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MacacaCsvUploader;

public class MacacaCsvUploader : BasePlugin
{
    public override string ModuleName => "Macaca CSV Uploader";
    public override string ModuleVersion => "2.1.0";
    public override string ModuleAuthor => "Macaca Sports";

    private static readonly HttpClient Client = new HttpClient();

    private CancellationTokenSource? _cts;
    private string _workerUrl = "";
    private string _token = "";
    private string _serverRoot = "";
    private int _pollSeconds = 8;
    private int _stableChecks = 3;
    private string _statsDirectory = "csgo/MatchZy_Stats";

    private class Config
    {
        public string StatsDirectory { get; set; } = "csgo/MatchZy_Stats";
        public string WorkerUrl { get; set; } = "";
        public string Token { get; set; } = "";
        public int PollSeconds { get; set; } = 8;
        public int StableChecks { get; set; } = 3;
    }

    public override void Load(bool hotReload)
    {
        try
        {
            _serverRoot = Directory.GetCurrentDirectory();

            string configPath = Path.Combine(
                _serverRoot,
                "csgo/addons/counterstrikesharp/configs/plugins/MacacaCsvUploader/MacacaCsvUploader.json"
            );

            if (!File.Exists(configPath))
            {
                Console.WriteLine("[MacacaUploader] Config não encontrado.");
                return;
            }

            Config? config = JsonSerializer.Deserialize<Config>(
                File.ReadAllText(configPath)
            );

            if (config == null ||
                string.IsNullOrWhiteSpace(config.WorkerUrl) ||
                string.IsNullOrWhiteSpace(config.Token))
            {
                Console.WriteLine("[MacacaUploader] URL ou Token inválido.");
                return;
            }

            _workerUrl = config.WorkerUrl.TrimEnd('/');
            _token = config.Token;
            _pollSeconds = Math.Clamp(config.PollSeconds, 5, 300);
            _stableChecks = Math.Clamp(config.StableChecks, 1, 10);
            _statsDirectory = config.StatsDirectory;

            _cts = new CancellationTokenSource();

            Task.Run(() => MonitorFolders(_cts.Token));

            Console.WriteLine("[MacacaUploader] Monitor CSV + JSON iniciado.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[MacacaUploader] Erro: {ex.Message}");
        }
    }

    private async Task MonitorFolders(CancellationToken token)
    {
        string csvFolder = Path.Combine(_serverRoot, _statsDirectory);
        string jsonFolder = Path.Combine(_serverRoot, "csgo/MatchZyDataBackup");

        while (!token.IsCancellationRequested)
        {
            await ScanFolder(csvFolder, ".csv", "/matchzy/csv", token);
            await ScanFolder(jsonFolder, ".json", "/matchzy/backup", token);

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(_pollSeconds), token);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private async Task ScanFolder(
        string folder,
        string extension,
        string endpoint,
        CancellationToken token)
    {
        if (!Directory.Exists(folder))
            return;

        foreach (string file in Directory.GetFiles(folder, "*" + extension))
        {
            try
            {
                if (!await IsFileReady(file, token))
                    continue;

                await UploadFile(file, endpoint, token);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[MacacaUploader] Erro {Path.GetFileName(file)}: {ex.Message}");
            }
        }
    }

    private async Task<bool> IsFileReady(string file, CancellationToken token)
    {
        try
        {
            long previousSize = -1;

            for (int i = 0; i < _stableChecks; i++)
            {
                var info = new FileInfo(file);

                if (!info.Exists || info.Length == 0)
                    return false;

                if (previousSize != -1 && info.Length != previousSize)
                    return false;

                previousSize = info.Length;

                await Task.Delay(1000, token);
            }

            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);

            return stream.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    private async Task UploadFile(string file, string endpoint, CancellationToken token)
    {
        byte[] content = await File.ReadAllBytesAsync(file, token);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            _workerUrl + endpoint
        );

        request.Headers.Add("X-MACACA-TOKEN", _token);
        request.Headers.Add("X-Filename", Uri.EscapeDataString(Path.GetFileName(file)));

        request.Content = new ByteArrayContent(content);

        request.Content.Headers.ContentType = new MediaTypeHeaderValue(
            endpoint == "/matchzy/csv" ? "text/csv" : "application/json"
        );

        using HttpResponseMessage response = await Client.SendAsync(request, token);

        string result = await response.Content.ReadAsStringAsync(token);

        if (response.IsSuccessStatusCode)
        {
            Console.WriteLine($"[MacacaUploader] Enviado: {Path.GetFileName(file)}");
        }
        else
        {
            Console.WriteLine($"[MacacaUploader] HTTP {(int)response.StatusCode}: {result}");
        }
    }

    public override void Unload(bool hotReload)
    {
        _cts?.Cancel();
        _cts?.Dispose();

        Console.WriteLine("[MacacaUploader] Monitor encerrado.");
    }
}
