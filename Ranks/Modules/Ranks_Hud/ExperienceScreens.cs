using CounterStrikeSharp.API.Core;

namespace RanksHud;

public sealed partial class RanksHud
{
    private void InfoLabel(CCSPlayerController p, Viewer v) =>
        Text(menu, p, v, "infoLabel", v.Context?.Season is { } season ? season.Title + "   ·   Начисления XP" : "Как начисляется опыт");

    private void AwardInfo(CCSPlayerController p, Viewer v)
    {
        var rules = feed?.ReadAwardRules().Select(rule => new Row(rule)).ToArray() ?? [];
        void Draw(PublicSeason? season, bool offline = false)
        {
            var details = season?.Status ?? "";
            if (season?.Start != null || season?.End != null)
                details += $"\nНачало: {season.Start ?? "уточняется"}   ·   Конец: {season.End ?? "уточняется"} ({season.Zone})";
            if (season?.Rounds is > 0) details += $"\nДля участия в рейтинге: {season.Rounds} раундов.";
            if (offline) details += "\nНе удалось обновить сведения о сезоне.";
            if (feed == null) details += "\nПравила начисления недоступны на этой версии Core.";
            Page(p, v, "info", season?.Title ?? "Как начисляется опыт", details.Trim(), rules);
        }
        Draw(v.Context?.Season);
        if (!site.Configured) return;
        Request(v, HudSite.Screen("context"), (_, data) => {
            var previous = v.Context?.Season;
            v.Context = data;
            if (data.Season != previous) Draw(data.Season);
        }, unavailable: () => Draw(v.Context?.Season, offline: true));
    }

    private static string AwardReason(string? key, string? weapon) => key switch {
        "PerKill" => "Убийство", "PerDeath" => "Смерть", "AssistingInAKill" => "Помощь",
        "KillingAnAlly" => "Убийство союзника", "suicide" => "Самоубийство",
        "MurderToTheHead" => "В голову", "KillingThroughWall" => "Через стену",
        "MurderThroughSmoke" => "Через дым", "MurderWithoutScope" => "Без прицела",
        "BlindMurder" => "В ослеплении", "MurderWith" => weapon ?? "Бонус оружия",
        "Mvp" => "Лучший игрок раунда", "WinningRound" => "Победа в раунде", "LosingRound" => "Поражение в раунде",
        "dropping_bomb" => "Сброс бомбы", "defusing_bomb" => "Обезвреживание", "raising_bomb" => "Подбор бомбы",
        "planting_bomb" => "Установка бомбы", _ => "Изменение опыта"
    };

    private void OnGameplayAward(CCSPlayerController player, int delta, string? key, string? weapon)
    {
        if (!viewers.TryGetValue(player.Slot, out var v) || !v.PrefsReady ||
            !(v.Prefs.XpChat || (v.Prefs.XpPopup && v.Screen.Length == 0))) return;
        var amounts = v.Awards ??= new();
        string reason = AwardReason(key, weapon);
        amounts[reason] = amounts.GetValueOrDefault(reason) + delta;
        if (v.FlushAward == null) ScheduleAwards(v);
    }

    private void ScheduleAwards(Viewer v) => v.FlushAward = AddTimer(.25f, () => FlushAwards(v));

    private void FlushAwards(Viewer v)
    {
        v.FlushAward = null;
        if (Resolve(v) is not { } p || v.Awards is not { Count: > 0 } amounts) return;
        long total = amounts.Values.Sum();
        string score = $"{total:+#;-#;0} XP";
        string detail = amounts.Count == 1 ? amounts.Keys.First() :
            string.Join(" · ", amounts.Select(pair => $"{pair.Key} {pair.Value:+#;-#;0}"));
        amounts.Clear();
        if (v.Prefs.XpChat) p.PrintToChat($" [4ill.ru] {score}  ·  {detail}");
        if (!v.Prefs.XpPopup || v.Screen.Length != 0 || award == null) return;
        if (!award.IsOpenFor(p)) award.Open(p);
        if (!award.IsOpenFor(p)) return;
        award.SetVariableFor(p, "awardAmount", score);
        award.SetVariableFor(p, "awardReason", detail);
        v.HideAward?.Kill();
        v.HideAward = AddTimer(2.4f, () => {
            v.HideAward = null;
            if (Resolve(v) is { } current) award.Close(current);
        });
    }
}
