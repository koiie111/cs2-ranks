using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Timers;
using Microsoft.Extensions.Logging;
using RanksApi;

public sealed class Probe : BasePlugin
{
    public override string ModuleName => "Ranks HUD Core comparison QA";
    public override string ModuleVersion => "1.0";
    private CounterStrikeSharp.API.Modules.Timers.Timer? _timer;
    private readonly List<Sample> _samples = new();
    private record Sample(string Name, double Us, long Bytes);

        public override void Load(bool hotReload) => AddTimer(1.0f, Auto, TimerFlags.REPEAT);
    private bool _started; private bool _authorized;
    private void Auto()
    {
        if (_started) return;
        var human = Utilities.GetPlayers().FirstOrDefault(p => !p.IsBot && !p.IsHLTV);
        if (human != null && human.TeamNum is not (2 or 3))
        {
            human.SwitchTeam(CounterStrikeSharp.API.Modules.Utils.CsTeam.CounterTerrorist);
            human.Respawn();
            return;
        }
        var api = IRanksApi.Capability.Get();
                if (human == null || api == null) return;
        if (api.GetPlayerExperience(human) < 0)
        {
            if (!_authorized)
            {
                _authorized = true;
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var instance = api.GetType().GetField("_ranks", flags)!.GetValue(api)!;
                instance.GetType().GetMethod("OnClientAuthorized", flags)!.Invoke(instance,
                    new object[] { human.Slot, new CounterStrikeSharp.API.Modules.Entities.SteamID(human.SteamID) });
            }
            return;
        }
        var rules = Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules").FirstOrDefault()?.GameRules;
        if (rules is not { WarmupPeriod: false })
        {
            Server.ExecuteCommand("mp_warmup_end");
            return;
        }
        _started = true;

        Run(null, null!);
    }

    private void Run(CCSPlayerController? caller, CommandInfo command)
    {
        if (caller != null || _timer != null) return;
        var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var api = IRanksApi.Capability.Get() ?? throw new InvalidOperationException("Ranks API unavailable");
        var instance = api.GetType().GetField("_ranks", flags)!.GetValue(api)!;
        var type = instance.GetType();
        var save = type.GetMethod("UpdateUserStatsTimer", flags)!.CreateDelegate<Action>(instance);
        var fire = type.GetMethod("EventWeaponFire", flags)!.CreateDelegate<Func<EventWeaponFire, GameEventInfo, HookResult>>(instance);
        var hurt = type.GetMethod("EventPlayerHurt", flags)!.CreateDelegate<Func<EventPlayerHurt, GameEventInfo, HookResult>>(instance);
        var round = type.GetMethod("EventRoundEnd", flags)!.CreateDelegate<Func<EventRoundEnd, GameEventInfo, HookResult>>(instance);
        var death = type.GetMethod("EventPlayerDeath", flags)!.CreateDelegate<Func<EventPlayerDeath, GameEventInfo, HookResult>>(instance);
        var tick = 0;
        _samples.Clear();
        _timer = AddTimer(0.05f, () =>
        {
            var players = Utilities.GetPlayers();
            var human = players.SingleOrDefault(p => !p.IsBot && !p.IsHLTV);
            if (human == null || human.TeamNum is not (2 or 3))
            {
                Finish("expected one human on a team");
                return;
            }
            tick++;
            var fireEvent = new EventWeaponFire(true) { Userid = human, Weapon = "ak47" };
            var hurtEvent = new EventPlayerHurt(true) { Attacker = human, Userid = human };
            var deathEvent = new EventPlayerDeath(true) { Userid = human, Attacker = human, Weapon = "ak47" };
            var roundEvent = new EventRoundEnd(true) { Winner = human.TeamNum };
            try
            {
                for (var index = 0; index < 6; index++)
                {
                    Measure(index == 0 ? "weapon_fire_first" : "weapon_fire_same", () => fire(fireEvent, null!), tick > 64);
                    Measure("player_hurt", () => hurt(hurtEvent, null!), tick > 64);
                }
                if (tick % 10 == 0)
                {
                    Measure("player_death_suicide", () => death(deathEvent, null!), tick > 64);
                    Measure("round_end", () => round(roundEvent, null!), tick > 64);
                }
                if (tick % 20 == 0) Measure("save_timer_body", save, tick > 64);
                if (tick == 384) Finish("ok");
            }
            catch (Exception error) { Finish(error.GetType().Name + ": " + error.Message); }
            finally
            {
                fireEvent.Free();
                hurtEvent.Free();
                deathEvent.Free();
                roundEvent.Free();
            }
        }, TimerFlags.REPEAT | TimerFlags.STOP_ON_MAPCHANGE);

    }

    private void Measure(string name, Action operation, bool record)
    {
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        operation();
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        if (record) _samples.Add(new Sample(name, elapsed, GC.GetAllocatedBytesForCurrentThread() - bytes));
    }

    private void Finish(string outcome)
    {
        _timer?.Kill();
        _timer = null;
        File.WriteAllText(Path.Combine(ModuleDirectory, "results.json"), JsonSerializer.Serialize(new { outcome, samples = _samples }));
        Logger.LogInformation("Ranks QA finished: {Outcome}", outcome);  AddTimer(6f, () => Server.ExecuteCommand("quit"));
    }
}
