using System.Diagnostics;
using System.Reflection;
using System.Linq.Expressions;
using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using RanksApi;

public sealed class HudQa : BasePlugin
{
    public override string ModuleName => "Isolated Ranks HUD QA";
    public override string ModuleVersion => "1";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private IRanksHudApi? hud;
    private IRanksApi? core;
    private CCSPlayerController? player;
    private bool ready, authorized;
    private string last = "";
    private string phase = "idle";
    private int iterations;
    private readonly List<Row> rows = new(10000);
    private readonly long[] ticks = new long[10000];
    private int tickCount;
    private long previousTick;
    private Action? paint;
    private Action<CCSPlayerController,int,int>? detached;
    private CounterStrikeSharp.API.Modules.Timers.Timer? phaseTimer;
    private record Row(string Name, double Us, long Bytes);
    private record Command(string Id, string Action, int Value = 0);
    private object Target => hud!.OpenScreen!.Target!;
    private object Field(string name) => Target.GetType().GetField(name,Flags)!.GetValue(Target)!;
    public override void Load(bool hotReload)
    {
        var existing=Path.Combine(ModuleDirectory,"command.json");
        if(File.Exists(existing))last=File.ReadAllText(existing);
        AddTimer(.25f, Poll, CounterStrikeSharp.API.Modules.Timers.TimerFlags.REPEAT);
        RegisterListener<Listeners.OnTick>(() => {
            var now = Stopwatch.GetTimestamp();
            if (phase != "idle" && iterations > 8 && previousTick != 0 && tickCount < ticks.Length)
                ticks[tickCount++] = now - previousTick;
            previousTick = now;
        });
    }
    private void Poll()
    {
        if (!ready)
        {
            player = Utilities.GetPlayers().FirstOrDefault(p => p.IsValid && !p.IsBot && !p.IsHLTV);
            core ??= IRanksApi.Capability.Get();
            hud ??= IRanksHudApi.Capability.Get();
            if (player == null || core == null || hud?.OpenScreen == null) return;
            if (player.TeamNum is not (2 or 3)) { player.SwitchTeam(CsTeam.CounterTerrorist); player.Respawn(); return; }
            if (core.GetPlayerExperience(player) < 0)
            {
                if (!authorized)
                {
                    authorized=true;
                    var instance=core.GetType().GetField("_ranks",Flags)!.GetValue(core)!;
                    instance.GetType().GetMethod("OnClientAuthorized",Flags)!.Invoke(instance,
                        new object[]{player.Slot,new CounterStrikeSharp.API.Modules.Entities.SteamID(player.SteamID)});
                }
                return;
            }
            Server.ExecuteCommand("bot_kick; bot_quota 0; mp_warmup_end; mp_ignore_round_win_conditions 1; engine_no_focus_sleep 0; fps_max 120; fps_max_ui 120");
            ready=true;
            File.WriteAllText(Path.Combine(ModuleDirectory,"ready.json"),"{\"ready\":true}");
            Console.WriteLine("RANKS_HUD_QA READY");
        }
        var path=Path.Combine(ModuleDirectory,"command.json");
        if (!File.Exists(path)) return;
        var text=File.ReadAllText(path);
        if (text==last) return;
        last=text;
        try
        {
            var command=JsonSerializer.Deserialize<Command>(text,new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
            switch(command.Action)
            {
                case "hideconsole": player!.ExecuteClientCommand("hideconsole"); Server.ExecuteCommand("hideconsole"); break;
                case "progress": SetProgress(true); break;
                case "routecommit":
                    for(var route=0;route<Math.Clamp(command.Value,1,2);route++)Route("ranks_commit");
                    break;
                case "routecancel": Route("ranks_cancel"); break;
                case "pause":
                    var owner=core!.GetType().GetField("_ranks",Flags)!.GetValue(core)!;
                    var enabled=owner.GetType().GetField("RanksEnable",Flags)!.GetValue(owner)!;
                    enabled.GetType().GetProperty("Value")!.SetValue(enabled,false);
                    break;
                case "resolution":
                    player!.ExecuteClientCommand(command.Value==2?"mat_setvideomode 1920 1080 1":command.Value==1?"mat_setvideomode 1280 960 1":"mat_setvideomode 1024 768 1");
                    break;
                case "unthrottle": Server.ExecuteCommand("engine_no_focus_sleep 0; fps_max 120; fps_max_ui 120"); break;
                case "baseline": StartPerf("baseline"); break;
                case "promotionperf": StartPerf("closed-promotion"); break;
                case "diagnose":
                    var config=Target.GetType().GetProperty("Config")!.GetValue(Target)!;
                    var transport=Field("site");
                    var menu=Field("menu");
                    var isOpen=(bool)menu.GetType().GetMethod("IsOpenFor",new[]{typeof(CCSPlayerController)})!.Invoke(menu,new object[]{player!})!;
                    var active=((System.Collections.IDictionary)Field("viewers"))[player!.Slot]!;
                    var visibility=(System.Collections.IDictionary)active.GetType().GetField("Visibility")!.GetValue(active)!;
                    var context=active.GetType().GetField("Context")!.GetValue(active);
                    File.WriteAllText(Path.Combine(ModuleDirectory,"diagnose.json"),JsonSerializer.Serialize(new {
                        configured=transport.GetType().GetProperty("Configured")!.GetValue(transport),
                        website=config.GetType().GetProperty("Website")!.GetValue(config),
                        serverId=config.GetType().GetProperty("ServerId")!.GetValue(config),
                        environmentPresent=!string.IsNullOrEmpty(Environment.GetEnvironmentVariable((string)config.GetType().GetProperty("ApiKeyEnvironment")!.GetValue(config)!)),
                        menuOpen=isOpen, points=hud!.Read(player!)?.Points, thresholds=hud.Thresholds,
                        screen=active.GetType().GetField("Screen")!.GetValue(active),
                        confirmPending=active.GetType().GetField("ConfirmAction")?.GetValue(active)!=null,
                        decayVisible=visibility.Contains(("RanksDecay","show"))?(bool?)visibility[("RanksDecay","show")]:null,
                        ordinaryDecayPolicy=context?.GetType().GetProperty("MonthlyDecay")?.GetValue(context),
                        eventConstructors=Target.GetType().GetMethod("MenuEvent",Flags)!.GetParameters()[0].ParameterType.GetConstructors()
                            .Select(constructor=>constructor.GetParameters().Select(parameter=>new{parameter.Name,Type=parameter.ParameterType.FullName}).ToArray()).ToArray()
                    }));
                    break;
                case "open":
                    player!.ExecuteClientCommandFromServer("css_ranks");
                    break;
                case "screen": hud!.OpenScreen!(player!,command.Value==1?"stats":"home"); break;
                case "close": ClosePanels(); break;
                case "visual": Visual(); break;
                case "xp": core!.GivePlayerExperience(player!,command.Value); break;
                case "setxp": core!.SetPlayerExperience(player!,Math.Max(0,command.Value)); break;
                case "reload":
                    var ranks=core!.GetType().GetField("_ranks",Flags)!.GetValue(core)!;
                    ranks.GetType().GetMethod("OnCmdReloadCfg",Flags)!.Invoke(ranks,new object?[]{null,null});
                    break;
                case "adminconfirm": player!.ExecuteClientCommandFromServer("css_lr_giveexp #"+player.UserId+" 100"); break;
                case "perf": StartPerf(command.Value==1?"home":command.Value==2?"stats":"closed"); break;
                case "openburst":
                    var observations=new List<Row>();
                    for(var index=0;index<Math.Clamp(command.Value,1,48);index++)
                    {
                        var allocation=GC.GetAllocatedBytesForCurrentThread();var start=Stopwatch.GetTimestamp();
                        hud!.OpenScreen!(player!,"leaders");
                        observations.Add(new("same_controller_open",Stopwatch.GetElapsedTime(start).TotalMicroseconds,GC.GetAllocatedBytesForCurrentThread()-allocation));
                    }
                    File.WriteAllText(Path.Combine(ModuleDirectory,"openburst-"+command.Value+".json"),JsonSerializer.Serialize(observations));
                    break;
                case "quit": Server.ExecuteCommand("quit"); break;
            }
            File.WriteAllText(Path.Combine(ModuleDirectory,"ack.json"),JsonSerializer.Serialize(new{command.Id,command.Action}));
        }
        catch(Exception error)
        {
            File.WriteAllText(Path.Combine(ModuleDirectory,"error.json"),JsonSerializer.Serialize(new{error=error.ToString()}));
        }
    }
    private void Route(string element)
    {
        var method=Target.GetType().GetMethod("MenuEvent",Flags)!;
        var type=method.GetParameters()[0].ParameterType;
        var value=Activator.CreateInstance(type)!;
        type.GetProperty("Player")!.SetValue(value,player);
        var action=type.GetProperty("Action")!;
        action.SetValue(value,Enum.Parse(action.PropertyType,"Button"));
        type.GetProperty("ElementId")!.SetValue(value,element);
        method.Invoke(Target,new[]{value});
    }
    private void SetProgress(bool enabled)
    {
        var viewers=(System.Collections.IDictionary)Field("viewers");
        var viewer=viewers[player!.Slot]!;
        var pref=viewer.GetType().GetField("Prefs")!;
        pref.SetValue(viewer,Activator.CreateInstance(pref.FieldType,new object[]{false,enabled}));
    }
    private void Visual()
    {
        SetProgress(true);
        hud!.OpenScreen!(player!,"home");
        var viewers=(System.Collections.IDictionary)Field("viewers");
        var viewer=viewers[player!.Slot]!;
        Target.GetType().GetMethod("ShowBar",Flags)!.Invoke(Target,new object[]{player!,viewer});
        var panel=Field("toast");
        panel.GetType().GetMethod("Open",new[]{typeof(CCSPlayerController)})!.Invoke(panel,new object[]{player!});
        panel.GetType().GetMethod("SetVariableFor",new[]{typeof(CCSPlayerController),typeof(string),typeof(string)})!
            .Invoke(panel,new object[]{player!,"promotion","Gold Nova II"});
        panel.GetType().GetMethod("SetClassFor",new[]{typeof(CCSPlayerController),typeof(string),typeof(string),typeof(bool)})!
            .Invoke(panel,new object[]{player!,"PromotionIcon","competitive8",true});
    }
    private void ClosePanels()
    {
        foreach(var name in new[]{"menu","bar","toast"})
        {
            var panel=Field(name);
            panel.GetType().GetMethod("Close",new[]{typeof(CCSPlayerController)})!.Invoke(panel,new object[]{player!});
        }
        // Force no optional progress/promotion effects for the closed/paint comparison.
        var viewers=(System.Collections.IDictionary)Field("viewers");
        var viewer=viewers[player!.Slot]!;
        var pref=viewer.GetType().GetField("Prefs")!;
        pref.SetValue(viewer,Activator.CreateInstance(pref.FieldType,new object[]{false,false}));
    }
    private void StartPerf(string name)
    {
        phaseTimer?.Kill();
        RestoreObserver();
        phase=name; iterations=0;rows.Clear();tickCount=0;previousTick=0;
        ClosePanels();
        var configuration=Target.GetType().GetProperty("Config")!.GetValue(Target)!;
        configuration.GetType().GetProperty("ExternalPromotion")!.SetValue(configuration,false);
        if(name=="closed-promotion")
        {
            var viewers=(System.Collections.IDictionary)Field("viewers");
            var viewer=viewers[player!.Slot]!;
            var pref=viewer.GetType().GetField("Prefs")!;
            pref.SetValue(viewer,Activator.CreateInstance(pref.FieldType,new object[]{true,false}));
        }
        if(name is "home" or "stats") hud!.OpenScreen!(player!,name);
        if(name is "home" or "stats")
        {
            var viewers=(System.Collections.IDictionary)Field("viewers");
            var viewer=viewers[player!.Slot]!;
            var method=Target.GetType().GetMethod(name=="home"?"PaintProgress":"DrawStats",Flags)!;
            var arguments=name=="home"
                ? new Expression[]{Expression.Constant(Field("menu")),Expression.Constant(player!),Expression.Constant(viewer),Expression.Constant("Hero")}
                : new Expression[]{Expression.Constant(player!),Expression.Constant(viewer)};
            paint=Expression.Lambda<Action>(Expression.Call(Expression.Constant(Target),method,arguments)).Compile();
        }
        if(name=="baseline")
        {
            detached=Target.GetType().GetMethod("PointsChanged",Flags)!
                .CreateDelegate<Action<CCSPlayerController,int,int>>(Target);
            hud!.PointsChanged-=detached;
        }
        phaseTimer=AddTimer(.25f,Sample,CounterStrikeSharp.API.Modules.Timers.TimerFlags.REPEAT);
    }
    private void Sample()
    {
        // Only one phase timer is active; stale phase timers are removed below.
        if(phase=="idle")return;
        iterations++;
        for(int i=0;i<16;i++) Measure("applied_xp",()=>core!.GivePlayerExperience(player!,1));
        if(phase is "home" or "stats")Measure("paint_body",paint!);
        if(iterations<48)return;
        var completed=phase;
        var intervals=ticks.Take(tickCount).Select(t=>t*1000.0/Stopwatch.Frequency).ToArray();
        File.WriteAllText(Path.Combine(ModuleDirectory,"perf-"+completed+".json"),JsonSerializer.Serialize(new{phase=completed,iterations,rows,tickIntervalsMs=intervals}));
        phase="idle";
        RestoreObserver();
        phaseTimer?.Kill(); phaseTimer=null;
        // The driver remains idle for visual inspection; next phase is explicitly requested.
    }
    private void RestoreObserver()
    {
        if(detached==null)return;
        hud!.PointsChanged+=detached;
        detached=null;
    }
    public override void Unload(bool hotReload) => RestoreObserver();
    private void Measure(string name,Action operation)
    {
        var bytes=GC.GetAllocatedBytesForCurrentThread();var time=Stopwatch.GetTimestamp();
        operation();
        var elapsed=Stopwatch.GetElapsedTime(time).TotalMicroseconds;
        var allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
        if(iterations>8)rows.Add(new(name,elapsed,allocated));
    }
}
