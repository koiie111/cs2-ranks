using System.Globalization;
using CounterStrikeSharp.API.Core;

namespace RanksHud;

public sealed partial class RanksHud
{
    private void InfoLabel(CCSPlayerController p, Viewer v) =>
        Text(menu, p, v, "infoLabel", v.Context?.Season is { } season ? season.Title + "   ·   Начисления XP" : "Как начисляется опыт");

    private void AwardInfo(CCSPlayerController p, Viewer v)
    {
        var gains = new List<(string Name, int Points)>();
        var losses = new List<(string Name, int Points)>();
        var notes = new List<string>();
        foreach (var rule in feed?.ReadAwardRules() ?? []) {
            // The v1 Core/DM feed supplies fixed rates as "name   ±N XP". Keep all
            // other rules verbatim, including rank-dependent formulas.
            var rate = rule.EndsWith(" XP", StringComparison.Ordinal) ? rule.AsSpan(0, rule.Length - 3) : default;
            int separator = rate.LastIndexOf("   ", StringComparison.Ordinal);
            if (separator > 0 && int.TryParse(rate[(separator + 3)..],
                    NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int points)) {
                (points < 0 ? losses : gains).Add((rule[..separator], points));
            } else notes.Add(rule);
        }
        if (feed == null) notes.Add("Правила начисления недоступны на этой версии Core.");

        Page(p, v, "info", "Как начисляется опыт", "");
        const int perPage = 5;
        int pages = Math.Max(1, (Math.Max(gains.Count, losses.Count) + perPage - 1) / perPage);
        void DrawColumn(string id, List<(string Name, int Points)> rates, int offset)
        {
            Show(p, v, id, offset < rates.Count);
            for (int i = 0; i < perPage; i++) {
                string row = id + i;
                Show(p, v, row, offset + i < rates.Count);
                if (offset + i >= rates.Count) continue;
                var (name, points) = rates[offset + i];
                Text(menu, p, v, row + "Name", name);
                Text(menu, p, v, row + "Value", (points < 0 ? "−" : "+") + N(Math.Abs((long)points)) + " XP");
            }
        }
        void DrawPage(int index)
        {
            v.Page = Math.Clamp(index, 0, pages - 1);
            int offset = v.Page * perPage;
            DrawColumn("GuideGain", gains, offset);
            DrawColumn("GuideLoss", losses, offset);
            Variant(menu, p, v, "GuideLoss", offset < gains.Count && offset < losses.Count ? "split" : "");
            Show(p, v, "ranks_prev", v.Page > 0);
            Show(p, v, "ranks_next", v.Page + 1 < pages);
            Show(p, v, "PageNumber", pages > 1);
            if (pages > 1) Text(menu, p, v, "pageNumber", $"{v.Page + 1} / {pages}");
        }

        void DrawSeason(PublicSeason? season, bool offline = false)
        {
            Show(p, v, "GuideSeason", season != null);
            if (season != null) {
                Text(menu, p, v, "guideSeason", season.Title);
                Text(menu, p, v, "guideStatus", season.Status);
                Show(p, v, "GuideDates", season.Start != null || season.End != null);
                Text(menu, p, v, "guideStart", season.Start ?? "Уточняется");
                Text(menu, p, v, "guideEnd", season.End ?? "Уточняется");
                var meta = new List<string>();
                if (!string.IsNullOrEmpty(season.Zone)) meta.Add(season.Zone);
                if (season.Rounds is > 0) meta.Add($"Раундов для зачёта: {season.Rounds}");
                Show(p, v, "GuideMeta", meta.Count > 0);
                Text(menu, p, v, "guideMeta", string.Join("   ·   ", meta));
            }
            var conditions = string.Join("\n", notes);
            if (offline) conditions = (conditions + "\nНе удалось обновить сведения о сезоне.").Trim();
            Show(p, v, "GuideConditions", conditions.Length > 0);
            Text(menu, p, v, "guideConditions", conditions);
        }

        v.Controls["ranks_prev"] = () => DrawPage(v.Page - 1);
        v.Controls["ranks_next"] = () => DrawPage(v.Page + 1);
        DrawPage(0);
        DrawSeason(v.Context?.Season);
        if (!site.Configured) return;
        Request(v, HudSite.Screen("context"), (_, data) => {
            v.Context = data;
            DrawSeason(data.Season);
        }, unavailable: () => DrawSeason(v.Context?.Season, offline: true));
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
