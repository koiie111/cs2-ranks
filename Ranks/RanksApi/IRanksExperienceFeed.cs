using CounterStrikeSharp.API.Core;

namespace RanksApi;

/// <summary>Optional gameplay feedback from Core; invoked only after a nonzero applied change.</summary>
public interface IRanksExperienceFeed
{
    Action<CCSPlayerController, int, string?, string?>? GameplayAward { get; set; }
    IReadOnlyList<string> ReadAwardRules();
}
