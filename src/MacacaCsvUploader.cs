
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MacacaCsvUploader;

public class MacacaCsvUploader : BasePlugin
{
    public override string ModuleName => "Macaca CSV Uploader";
    public override string ModuleVersion => "2.0.0";
    public override string ModuleAuthor => "Macaca Sports";

    private static readonly HttpClient Client = new HttpClient();

    private CancellationTokenSource? _cts;
    private Task? _monitorTask;

    private string _workerUrl = "";
    private string _token = "";
    private string _serverRoot = "";

    private class UploaderConfig
    {
        public string WorkerUrl { get; set; } = "";
        public string Token { get; set; } = "";
        public int ScanIntervalSeconds { get; set; } = 15;
    }

    public override void Load(bool hotReload)
    {
        try
        {
            _serverRoot = Directory.GetCurrentDirectory();

            string configDir = Path.Combine(
                _serverRoot,
                "csgo",
                "addons",
                "counterstrikesharp",
                "configs",
                "plugins",
                "MacacaCsvUploader"
            );

            Directory.CreateDirectory(configDir);

            string configPath = Path.Combine(
                configDir,
                "MacacaCsvUploader.json"
            );

            if (!File.Exists(configPath))
            {
                var defaultConfig = new UploaderConfig
                {
                    WorkerUrl = "https://temporada-macaca-ingest.macacasports.workers.dev",
                    Token = "",
                    ScanIntervalSeconds = 15
                };

                File.WriteAllText(
                    configPath,
                    JsonSerializer.Serialize(
                        defaultConfig,
                        new JsonSerializerOptions { WriteIndented = true }
                    )
                );

                Console.WriteLine(
                    "[MacacaUploader] Config criado. Configure o Token antes de usar."
                );

                return;
            }

            var config = JsonSerializer.Deserialize<UploaderConfig>(
                File.ReadAllText(configPath)
            );

            if (config == null ||
                string.IsNullOrWhiteSpace(config.WorkerUrl) ||
                string.IsNullOrWhiteSpace(config.Token))
            {
                Console.WriteLine(
                    "[MacacaUploader] URL ou Token ausente na configuração."
                );

                return;
            }

            _workerUrl = config.WorkerUrl.TrimEnd('/');
            _token = config.Token;
            int interval = Math.Clamp(config.ScanIntervalSeconds, 5, 300);

            _cts = new CancellationTokenSource();

            _monitorTask = Task.Run(
                () => MonitorFolders(interval, _cts.Token)
            );

            Console.WriteLine(
                "[MacacaUploader] Monitor iniciado: CSV + JSON."
            );
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"[MacacaUploader] Erro ao iniciar: {ex.Message}"
            );
        }
    }

    private async Task MonitorFolders(
        int intervalSeconds,
        CancellationToken cancellationToken
    )
    {
        string csvFolder = Path.Combine(
            _serverRoot,
            "csgo",
            "MatchZy_Stats"
        );

        string jsonFolder = Path.Combine(
            _serverRoot,
            "csgo",
            "MatchZyDataBackup"
        );

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await ScanFolder(
                    csvFolder,
                    ".csv",
                    "/matchzy/csv",
                    cancellationToken
                );

                await ScanFolder(
                    jsonFolder,
                    ".json",
                    "/matchzy/backup",
                    cancellationToken
                );
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"[MacacaUploader] Erro no monitor: {ex.Message}"
                );
            }

            try
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(intervalSeconds),
                    cancellationToken
                );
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
        CancellationToken cancellationToken
    )
    {
        if (!Directory.Exists(folder))
            return;

        foreach (string file in Directory.GetFiles(
            folder,
            "*" + extension,
            SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                if (!await IsFileReady(file, cancellationToken))
                    continue;

                bool success = await UploadFile(
                    file,
                    endpoint,
                    cancellationToken
                );

                if (success)
                {
                    Console.WriteLine(
                        $"[MacacaUploader] Enviado: {Path.GetFileName(file)}"
                    );
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"[MacacaUploader] Falha em {Path.GetFileName(file)}: {ex.Message}"
                );
            }
        }
    }

    private async Task<bool> IsFileReady(
        string file,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var first = new FileInfo(file);

            if (!first.Exists || first.Length == 0)
                return false;

            long initialSize = first.Length;

            await Task.Delay(
                TimeSpan.FromSeconds(3),
                cancellationToken
            );

            var second = new FileInfo(file);

            if (!second.Exists || second.Length != initialSize)
                return false;

            using var stream = new FileStream(
                file,
                FileMode.Open,
                FileAccess.Read,
                FileShare.None
            );

            return stream.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    private async Task<bool> UploadFile(
        string file,
        string endpoint,
        CancellationToken cancellationToken
    )
    {
        byte[] content = await File.ReadAllBytesAsync(
            file,
            cancellationToken
        );

        string filename = Path.GetFileName(file);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            _workerUrl + endpoint
        );

        request.Headers.Add(
            "X-MACACA-TOKEN",
            _token
        );

        request.Headers.Add(
            "X-Filename",
            Uri.EscapeDataString(filename)
        );

        request.Content = new ByteArrayContent(content);

        request.Content.Headers.ContentType =
            new MediaTypeHeaderValue(
                endpoint == "/matchzy/csv"
                    ? "text/csv"
                    : "application/json"
            );

        using HttpResponseMessage response = await Client.SendAsync(
            request,
            cancellationToken
        );

        string responseText = await response.Content.ReadAsStringAsync(
            cancellationToken
        );

        if (response.IsSuccessStatusCode)
            return true;

        Console.WriteLine(
            $"[MacacaUploader] HTTP {(int)response.StatusCode} - {filename}: {responseText}"
        );

        return false;
    }

    public override void Unload(bool hotReload)
    {
        _cts?.Cancel();
        _cts?.Dispose();

        Console.WriteLine(
            "[MacacaUploader] Monitor encerrado."
        );
    }
}
