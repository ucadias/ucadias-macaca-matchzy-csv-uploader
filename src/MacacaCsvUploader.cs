using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using System.Net.Http;
using System.Text;

namespace MacacaCsvUploader;

public class MacacaCsvUploader : BasePlugin
{
    public override string ModuleName => "Macaca CSV Uploader";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "Macaca Sports";

    private static readonly HttpClient Client = new HttpClient();

    public override void Load(bool hotReload)
    {
        Console.WriteLine("[MacacaUploader] Plugin carregado.");
    }
}
