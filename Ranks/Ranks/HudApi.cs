using CounterStrikeSharp.API.Core;
using RanksApi;

namespace Ranks;

public partial class Ranks : IRanksHudApi, IRanksExperienceRules
{
    public ExperienceRules Experience
    {
        get
        {
            var e = Config.Events;
            var p = e.EventPlayerDeath;
            var a = e.Additionally;
            var b = e.EventPlayerBomb;
            return new(Config.MinPlayers, Config.TypeStatistics == 1, p.Kills, p.Deaths, p.Assists, p.Suicide,
                Config.TeamKillAllowed ? null : p.KillingAnAlly, a.Headshot, a.Penetrated, a.Thrusmoke,
                a.Noscope, a.Attackerblind, e.EventRoundEnd.Winner, e.EventRoundEnd.Loser, e.EventRoundMvp,
                b.PickUpBomb, b.DroppedBomb, b.PlantedBomb, b.DefusedBomb);
        }
    }

    public event Action<CCSPlayerController, int, int>? PointsChanged;
    public event Action<CCSPlayerController>? Loaded;
    public event Action<CCSPlayerController>? Resetting;
    public Func<CCSPlayerController, string, bool>? OpenScreen { get; set; }
    public Func<CCSPlayerController, CCSPlayerController, int, bool>? RequestAdjustment { get; set; }
    public bool ResetEnabled => Config.StatisticsResetEnabled;
    public int InitialPoints => Config.InitialExperiencePoints;
    public IReadOnlyList<(int Required, string Name, int Level)> Thresholds => _thresholds.Values;

    public RankSnapshot? Read(CCSPlayerController player)
    {
        if (!_sessions.TryGetValue(player.Slot, out var session) || session.SteamId.SteamId64 != player.SteamID ||
            !Users.TryGetValue(player.SteamID, out var u)) return null;
        return new(u.value, u.kills, u.deaths, u.assists, u.headshots, u.shoots, u.hits,
            u.round_win, u.round_lose, u.playtime + session.ElapsedSeconds(System.Diagnostics.Stopwatch.GetTimestamp()));
    }

    public bool Adjust(CCSPlayerController player, int expected, int delta)
    {
        long result = (long)expected + delta;
        if (!HasSession(player) || result is < 0 or > int.MaxValue || !Users.TryGetValue(player.SteamID, out var user) ||
            user.value != expected) return false;
        RanksApi.SetPlayerExperience(player, (int)result);
        return true;
    }

    public bool Reset(CCSPlayerController player) => Reset(player, _ => { });

    public bool Reset(CCSPlayerController player, Action<bool> completed)
    {
        ArgumentNullException.ThrowIfNull(completed);
        if (!ResetEnabled || !HasSession(player)) return false;
        ResetRank(player, completed);
        return true;
    }

    private bool HasSession(CCSPlayerController player) => player.IsValid &&
        _sessions.TryGetValue(player.Slot, out var session) && session.SteamId.SteamId64 == player.SteamID &&
        Users.ContainsKey(player.SteamID);

    internal void NotifyPoints(CCSPlayerController player, int before, int after)
    {
        if (before != after) PointsChanged?.Invoke(player, before, after);
    }
}
