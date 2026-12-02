using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using Microsoft.Extensions.Logging;
using PanoramaManager;
using RanksApi;

namespace RanksHud;

public sealed partial class RanksHud : BasePlugin, IPluginConfig<HudConfig>, IRanksPromotionOwner
{
    public override string ModuleName => "Ranks HUD";
    public override string ModuleVersion => "1.0.0";
    public HudConfig Config { get; set; } = new();
    public void OnConfigParsed(HudConfig config) => Config = config;
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
    private static string N(long value) => value.ToString("N0", Russian);
    private sealed record Settings(bool Promotion = true, bool Progress = false)
    {
        public bool XpChat { get; init; }
        public bool XpPopup { get; init; }
    }
    private sealed record Row(string Text, Action? Click = null, string? Icon = null, string? Rating = null, bool Confirm = false, SiteRow? Source = null, bool? Switch = null, bool Danger = false);
    private sealed class Viewer(CCSPlayerController player)
    {
        public readonly int Slot = player.Slot;
        public readonly ulong Steam = player.SteamID;
        public string Session = Guid.NewGuid().ToString("N");
        public string Screen = "";
        public string Standing = "—";
        public RankSnapshot? LastStats;
        public Settings Prefs = new();
        public bool PrefsReady, PendingPaint, FounderOpened, Busy, ResetInProgress;
        public SitePage? Context;
        public int Version, Page, ToastVersion;
        public readonly List<Row> Rows = [];
        public Action? ConfirmAction;
        public Dictionary<string, long>? Awards;
        public CounterStrikeSharp.API.Modules.Timers.Timer? FlushAward, HideAward;
        public readonly Dictionary<string, Action> Controls = [];
        public readonly Stack<Action> Back = [];
        public readonly Dictionary<(PanelHandle, string), string> Values = [];
        public readonly Dictionary<(PanelHandle, string), string> Variants = [];
        public readonly Dictionary<(string, string), bool> Visibility = [];
    }
    private readonly Dictionary<int, Viewer> viewers = [];
    private readonly SemaphoreSlim prefsLock = new(1, 1);
    private PanelHandle menu = null!, bar = null!, toast = null!;
    private IRanksHudApi api = null!;
    private IRanksHitDetails? hits;
    private IRanksExperienceFeed? feed;
    private PanelHandle? award;
    private HudSite site = null!;
    private string prefsPath = "";
    private volatile bool running;
    public bool OwnsPromotions(CCSPlayerController player) => running && Config.Enabled && !Config.ExternalPromotion;
    public override void Load(bool hotReload)
    {
        AddCommandListener("css_lvllegacy", (player, _) =>
        {
            if (running && player is { IsValid: true } && menu.IsOpenFor(player)) menu.Close(player);
            return HookResult.Continue;
        });
        AddCommand("css_ranks", "Мой рейтинг", (player, _) =>
        {
            if (player is { IsValid: true, IsBot: false } && !Open(player, "home"))
                player.ExecuteClientCommandFromServer("css_lvllegacy");
        });
    }
    public override void OnAllPluginsLoaded(bool hotReload)
    {
        if (!Config.Enabled) return;
        try { api = IRanksHudApi.Capability.Get()!; }
        catch (KeyNotFoundException) { Logger.LogWarning("Ranks HUD requires the v1 Core capability"); return; }
        if (api == null) return;
        try { hits = IRanksHitDetails.Capability.Get(); } catch (KeyNotFoundException) { }
        prefsPath = Path.Combine(ModuleDirectory, "preferences");
        string? fileKey = null;
        if (Config.UseApiKeyFile)
        {
            var keyPath = Path.GetFullPath(Path.Combine(ModuleDirectory, "..", "..", "configs", "plugins", "Ranks_Hud", "hud-site.key"));
            try { fileKey = File.ReadAllText(keyPath).Trim(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.LogWarning("Could not read the Ranks HUD API key file.");
            }
        }
        site = new(Config, fileKey);
        if (!site.Configured)
            Logger.LogWarning("Rank HUD website disabled. Check ServerId and environment variable {KeyVariable}", Config.ApiKeyEnvironment);
        Panorama.Init(this);
        menu = Spawn("menu", "RanksMenu", true);
        bar = Spawn("progress", "RanksProgress", false);
        toast = Spawn("promotion", "RanksPromotion", false);
        feed = api as IRanksExperienceFeed;
        if (feed != null) {
            award = Spawn("award", "RanksAward", false);
            award.OnEvent += e => {
                if (e.Action == PanelAction.Restored) award.Close(e.Player);
            };
            feed.GameplayAward = OnGameplayAward;
        }
        running = true;
        CounterStrikeSharp.API.Core.Capabilities.Capabilities.RegisterPluginCapability(IRanksPromotionOwner.Capability, () => this);
        menu.OnEvent += MenuEvent;
        bar.OnEvent += e =>
        {
            if (e.Action == PanelAction.Restored && Find(e.Player) is { } v)
            {
                Forget(v, bar); PaintProgress(bar, e.Player, v, "Progress");
            }
        };
        toast.OnEvent += e =>
        {
            if (e.Action == PanelAction.Restored) toast.Close(e.Player);
        };
        api.OpenScreen = Open;
        api.RequestAdjustment = CommandAdjustment;
        api.Resetting += OnResetting;
        api.Loaded += OnLoaded;
        api.PointsChanged += PointsChanged;
        RegisterListener<Listeners.OnClientDisconnect>(Disconnect);
        RegisterListener<Listeners.OnMapEnd>(() =>
        {
            foreach (int slot in viewers.Keys.ToArray()) Disconnect(slot);
        });
        RegisterEventHandler<EventPlayerDeath>((e, _) =>
        {
            if (e.Userid is { IsValid: true } p && menu.IsOpenFor(p)) menu.Close(p);
            return HookResult.Continue;
        });
        // A cold server has no global variables until the first map frame.
        // Core sends Loaded for ordinary joins. Rehydrate only the pre-existing sessions on reload.
        if (hotReload) Server.NextFrame(() => {
            if (!running) return;
            foreach (var p in Utilities.GetPlayers())
                if (p.IsValid && !p.IsBot) OnLoaded(p);
        });
    }

    private static PanelHandle Spawn(string name, string root, bool input) =>
        Panorama.Spawn("panorama/layout/custom_game/ranks_" + name + ".vxml_c", new LayoutContract
        {
            RootPanelId = root,
            RowCount = 0,
            RevealClass = "show",
            CaptureInput = input,
            CloseButtonId = input ? "ranks_x" : "",
            SpectatingMessage = "Меню недоступно при наблюдении. Откройте !lvllegacy."
        });

    private Viewer? Find(CCSPlayerController p) =>
        viewers.TryGetValue(p.Slot, out var v) && v.Steam == p.SteamID ? v : null;
    private CCSPlayerController? Resolve(Viewer v) =>
        running && viewers.GetValueOrDefault(v.Slot) == v && Utilities.GetPlayerFromSlot(v.Slot) is { IsValid: true } p && p.SteamID == v.Steam ? p : null;

    private void OnResetting(CCSPlayerController player)
    {
        if (Find(player) is { } v) v.ResetInProgress=true;
    }
    private void OnLoaded(CCSPlayerController p)
    {
        if (!running || !p.IsValid || p.IsBot) return;
        if (Find(p) is { } existing) { existing.ResetInProgress=false; ScheduleProgress(existing); return; }
        var v = new Viewer(p);
        viewers[p.Slot] = v;
        string path = PrefPath(v);
        _ = Task.Run(async () =>
        {
            Settings prefs = new();
            await prefsLock.WaitAsync();
            try
            {
                if (File.Exists(path)) prefs = JsonSerializer.Deserialize<Settings>(await File.ReadAllTextAsync(path)) ?? new();
            }
            catch (Exception ex) { Logger.LogWarning(ex, "Cannot read rank HUD settings"); }
            finally { prefsLock.Release(); }
            Server.NextFrame(() =>
            {
                if (Resolve(v) is not { } current) return;
                v.Prefs = prefs;
                v.PrefsReady = true;
                if (prefs.Progress) ShowBar(current, v);
                if (v.Screen == "prefs") Preferences(current, v);
            });
        });
    }
    private string PrefPath(Viewer v) => Path.Combine(prefsPath, v.Steam + ".json");

    private void SavePreferences(Viewer v, Settings prefs)
    {
        v.Prefs = prefs;
        string path = PrefPath(v);
        // Reserve queue order on the game thread. All file operations run in the background.
        var turn = prefsLock.WaitAsync();
        _ = Task.Run(async () =>
        {
            await turn;
            try
            {
                Directory.CreateDirectory(prefsPath);
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(prefs));
                File.Move(temp, path, true);
            }
            catch (Exception ex) { Logger.LogWarning(ex, "Cannot save rank HUD settings"); }
            finally { prefsLock.Release(); }
        });
    }
    private void Disconnect(int slot)
    {
        if (!viewers.Remove(slot, out var v)) return;
        v.FlushAward?.Kill();
        v.HideAward?.Kill();
        if (!v.FounderOpened) return;
        _ = Revoke(site,v.Steam,v.Session);
    }
    private Task Revoke(HudSite transport,ulong steam,string session) => Task.Run(async () =>
    {
        try { await transport.Read(steam,session,HudSite.Screen("disconnect")); }
        catch (Exception ex) { Logger.LogWarning("Rank HUD pairing close failed: {Type}",ex.GetType().Name); }
    });
    public override void Unload(bool hotReload)
    {
        if (!running) return;
        running = false;
        if (feed != null) feed.GameplayAward = null;
        api.Resetting -= OnResetting;
        api.Loaded -= OnLoaded;
        api.PointsChanged -= PointsChanged;
        api.OpenScreen = null;
        api.RequestAdjustment = null;
        var transport=site;
        var pending=viewers.Values.Where(v=>v.FounderOpened).Select(v=>Revoke(transport,v.Steam,v.Session)).ToArray();
        viewers.Clear();
        _ = Task.WhenAll(pending).ContinueWith(_=>transport.Dispose(),TaskScheduler.Default);
        Panorama.Shutdown();
    }

    private bool Open(CCSPlayerController p, string screen)
    {
        if (!running || !p.IsValid || p.IsBot) return false;
        if (Find(p) == null) OnLoaded(p);
        if (Find(p) is not { } v) return false;
        menu.Open(p);
        if (!menu.IsOpenFor(p)) return false;
        if (award?.IsOpenFor(p) == true) award.Close(p);
        if (bar.IsOpenFor(p)) bar.Close(p);
        if (toast.IsOpenFor(p)) toast.Close(p);
        Forget(v, menu);
        v.Back.Clear();
        if (screen == "home") Home(p, v);
        else Navigate(p, v, screen);
        return true;
    }
    private void Forget(Viewer v, PanelHandle panel)
    {
        foreach (var k in v.Values.Keys.Where(k => k.Item1 == panel).ToArray()) v.Values.Remove(k);
        // Remove old classes before rebuilding a restored panel.
        if (Resolve(v) is { } p)
            foreach (var k in v.Variants.Keys.Where(k => k.Item1 == panel).ToArray())
            {
                panel.SetClassFor(p, k.Item2, v.Variants[k], false); v.Variants.Remove(k);
            }
        if (panel == menu) v.Visibility.Clear();
    }
    private void Text(PanelHandle panel, CCSPlayerController p, Viewer v, string key, string text)
    {
        if (v.Values.TryGetValue((panel, key), out var old) && old == text) return;
        panel.SetVariableFor(p, key, text);
        v.Values[(panel, key)] = text;
    }
    private void Variant(PanelHandle panel, CCSPlayerController p, Viewer v, string id, string variant)
    {
        string? previous = v.Variants.GetValueOrDefault((panel, id));
        if (previous == variant) return;
        if (!string.IsNullOrEmpty(previous)) panel.SetClassFor(p, id, previous, false);
        if (variant.Length > 0) panel.SetClassFor(p, id, variant, true);
        v.Variants[(panel, id)] = variant;
    }
    private void Show(CCSPlayerController p, Viewer v, string id, bool visible)
    {
        if (v.Visibility.TryGetValue((id, "show"), out bool old) && old == visible) return;
        menu.SetClassFor(p, id, "show", visible);
        v.Visibility[(id, "show")] = visible;
    }
    private void MenuEvent(PanelEvent e)
    {
        var p = e.Player;
        if (!p.IsValid || Find(p) is not { } v) return;
        if (e.Action == PanelAction.Close)
        {
            v.Version++; v.Screen = ""; v.Rows.Clear(); v.Back.Clear(); v.Controls.Clear(); v.Busy = false;
            v.ConfirmAction = null;
            if (running && v.Prefs.Progress) ShowBar(p, v);
            return;
        }
        if (e.Action == PanelAction.Restored)
        {
            foreach (var (key, value) in v.Values)
                if (key.Item1 == menu) menu.SetVariableFor(p, key.Item2, value);
            foreach (var (key, variant) in v.Variants)
                if (key.Item1 == menu && variant.Length != 0) menu.SetClassFor(p, key.Item2, variant, true);
            foreach (var (key, visible) in v.Visibility) menu.SetClassFor(p, key.Item1, key.Item2, visible);
            return;
        }
        if (e.Action != PanelAction.Button || v.Screen.Length == 0) return;
        if (v.Controls.TryGetValue(e.ElementId, out var control))
        {
            if (!v.Busy) control();
            return;
        }
        switch (e.ElementId)
        {
            case "ranks_commit":
                if (!v.Busy && v.ConfirmAction is { } confirm) {
                    v.ConfirmAction = null;
                    confirm();
                }
                return;
            case "ranks_play": case "ranks_x": menu.Close(p); return;
            case "ranks_back":
                if (v.Back.TryPop(out var previous)) previous(); else menu.Close(p);
                return;
            case "ranks_prev":
            case "ranks_next":
                if (v.Screen == "board") return;
                v.Page = Math.Clamp(v.Page + (e.ElementId == "ranks_prev" ? -1 : 1), 0, Math.Max(0, (v.Rows.Count - 1) / 10));
                DrawRows(p, v); return;
        }
        if (v.Screen == "home" && e.ElementId is "ranks_stats" or "ranks_ladder" or "ranks_leaders" or "ranks_prefs" or "ranks_info" or "ranks_admin")
        {
            Navigate(p, v, e.ElementId[6..]); return;
        }
        if (v.Screen != "home" && !v.Busy && e.ElementId.StartsWith("ranks_row", StringComparison.Ordinal) &&
            int.TryParse(e.ElementId.AsSpan(9), out var index) && index is >= 0 and < 10)
        {
            index += v.Page * 10;
            if (index < v.Rows.Count) v.Rows[index].Click?.Invoke();
        }
    }
}
