using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Capabilities;

namespace RanksApi;

/// <summary>Single owner of rank promotions. True includes a player's choice to hide them.</summary>
public interface IRanksPromotionOwner
{
    static PluginCapability<IRanksPromotionOwner> Capability { get; } = new("ranks-hud:promotion-owner-v1");
    bool OwnsPromotions(CCSPlayerController player);
}
