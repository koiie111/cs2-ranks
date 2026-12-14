using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Capabilities;

namespace RanksApi;

public sealed record RankSnapshot(int Points, int Kills, int Deaths, int Assists, int Headshots, int Shots,
    int Hits, int Wins, int Losses, long Seconds);

/// <summary>Game-thread callbacks. Snapshot allocation is restricted to an explicit read.</summary>
public interface IRanksHudApi
{
    static PluginCapability<IRanksHudApi> Capability { get; } = new("ranks-core:hud-v1");
    event Action<CCSPlayerController, int, int>? PointsChanged;
    event Action<CCSPlayerController>? Loaded;
    event Action<CCSPlayerController>? Resetting;
    Func<CCSPlayerController, string, bool>? OpenScreen { get; set; }
    Func<CCSPlayerController, CCSPlayerController, int, bool>? RequestAdjustment { get; set; }
    RankSnapshot? Read(CCSPlayerController player);
    bool Adjust(CCSPlayerController player, int expected, int delta);
    bool Reset(CCSPlayerController player);
    bool Reset(CCSPlayerController player, Action<bool> completed);
    IReadOnlyList<(int Required, string Name, int Level)> Thresholds { get; }
    bool ResetEnabled { get; }
    int InitialPoints { get; }
}

// Optional read-only extension. Existing HUD consumers keep using the v1 capability.
public interface IRanksExperienceRules
{
    ExperienceRules Experience { get; }
}

public sealed record ExperienceRules(int MinimumPlayers, bool Dynamic, int Kill, int Death, int Assist,
    int Suicide, int? TeamPenalty, int Headshot, int Penetrated, int Smoke, int NoScope, int Blind,
    int Win, int Loss, int Mvp, int Pickup, int Drop, int Plant, int Defuse);

public interface IRanksHitDetails
{
    static PluginCapability<IRanksHitDetails> Capability { get; } = new("ranks-hits:hud-v1");
    int[]? ReadHits(CCSPlayerController player);
    Task<bool> ResetHits(CCSPlayerController player);
}
