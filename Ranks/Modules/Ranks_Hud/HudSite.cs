using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CounterStrikeSharp.API.Core;

namespace RanksHud;

public sealed class HudConfig : BasePluginConfig
{
    public bool Enabled { get; set; } = true;
    public string Website { get; set; } = "https://4ill.ru";
    public int ServerId { get; set; }
    public string ApiKeyEnvironment { get; set; } = "RANKS_HUD_API_KEY";
    public bool UseApiKeyFile { get; set; }
    public bool Premier { get; set; }
    public bool ExternalPromotion { get; set; }
}

internal sealed record BoardEntry(string Place, string Name, bool Mine, string? Kd, string? Time, string? Visit);
internal sealed record PodiumEntry(string Place, string Name);
internal sealed record BoardPage(string Mode, string Period, int Page, int Pages, int Type, string? Family);
internal sealed record SiteRow(string Label, JsonObject? Next, string? Link, string? Prompt, string? Icon, string? Rating, string? Command, string? Map, BoardEntry? Entry, PodiumEntry? Podium);
internal sealed record PublicSeason(string Title, string Status, string? Start, string? End, string? Zone, int? Rounds);
internal sealed class SitePage
{
    public PublicSeason? Season { get; init; }
    public BoardPage? Board { get; init; }
    public string? Title { get; init; }
    public string? Description { get; init; }
    public SiteRow[] Rows { get; init; } = [];
    public int Level { get; init; }
    public int? Place { get; init; }
    public int? Population { get; init; }
    [JsonPropertyName("monthly_decay")] public bool MonthlyDecay { get; init; }
    [JsonPropertyName("can_mutate")] public bool CanMutate { get; init; }
    [JsonPropertyName("rank_type")] public string? RankType { get; init; }
}

internal sealed record SiteError(string? Message);

internal sealed class HudSite(HudConfig config, string? fileKey = null) : IDisposable
{
    private readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(8) };
    private string? ApiKey => fileKey ?? Environment.GetEnvironmentVariable(config.ApiKeyEnvironment);
    public bool Configured => config.ServerId > 0 && !string.IsNullOrEmpty(ApiKey);
    internal static JsonObject Screen(string screen) => new() { ["screen"] = screen };

    public async Task<SitePage> Read(ulong steam, string session, JsonObject query)
    {
        if (!Configured) throw new InvalidOperationException("Сайт не подключён к этому серверу.");
        Uri endpoint = new(new Uri(config.Website), "/api/ranks-hud/v1/screen");
        if (endpoint.Scheme != "https" && !endpoint.IsLoopback) throw new InvalidOperationException("Для подключения сайта нужен HTTPS.");
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
        request.Content = JsonContent.Create(new { schema_version = 1, server_id = config.ServerId, steam = steam.ToString(), session, query });
        using var response = await client.SendAsync(request).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            SiteError? details = null;
            try { details = await response.Content.ReadFromJsonAsync<SiteError>().ConfigureAwait(false); }
            catch (JsonException) { }
            if (details?.Message is { Length: >0 and <=240 } message)
                throw new InvalidOperationException(message);
            if ((int)response.StatusCode == 403) throw new InvalidOperationException("Действие недоступно для этого режима или уровня доступа.");
            throw new HttpRequestException("Сайт недоступен.");
        }
        return await response.Content.ReadFromJsonAsync<SitePage>().ConfigureAwait(false) ?? throw new JsonException();
    }

    public string? Link(string value)
    {
        Uri origin = new(config.Website);
        return Uri.TryCreate(origin, value, out var link) && link.Scheme == origin.Scheme && link.Authority == origin.Authority ? link.AbsoluteUri : null;
    }
    public void Dispose() => client.Dispose();
}
