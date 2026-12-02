using System.Text.Json.Nodes;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using PanoramaManager;

namespace RanksHud;

public sealed partial class RanksHud
{
    private bool Premier(Viewer v) => v.Context?.RankType is { } family ? family == "premier" : Config.Premier;
    private int RankIndex(Viewer v, int xp)
    {
        if (Premier(v)) return Math.Clamp(xp / 5000, 0, 6);
        var ranks = api.Thresholds;
        int left = 0, right = ranks.Count;
        while (left < right)
        {
            int middle = left + (right - left) / 2;
            if (ranks[middle].Required <= xp) left = middle + 1; else right = middle;
        }
        return left;
    }
    private (int Index, int Min, int? Next, string Name, string Icon) Rank(Viewer v, int xp)
    {
        if (Premier(v))
        {
            int tier = Math.Clamp(xp / 5000, 0, 6);
            return (tier, tier * 5000, tier == 6 ? null : (tier + 1) * 5000, "Рейтинг Premier", "premier" + (tier * 5));
        }
        var ranks = api.Thresholds;
        int left = 0, right = ranks.Count;
        while (left < right)
        {
            int middle = left + (right - left) / 2;
            if (ranks[middle].Required <= xp) left = middle + 1; else right = middle;
        }
        var current = left == 0 ? (Required: 0, Name: "Новичок", Level: 0) : ranks[left - 1];
        var artwork = RankArtwork.Resolve(current.Name);
        return (current.Level, current.Required, left < ranks.Count ? ranks[left].Required : null, artwork.Name, artwork.Icon);
    }
    private void PaintProgress(PanelHandle panel, CCSPlayerController p, Viewer v, string prefix)
    {
        var stats = api.Read(p);
        if (panel == menu)
        {
            bool eligible = v.Context?.MonthlyDecay == true && stats?.Points >= 30_000;
            Text(menu, p, v, "decay", eligible ? MonthlyNotice : "");
            Show(p, v, "RanksDecay", eligible);
        }
        if (stats == null)
        {
            Text(panel, p, v, "points", "");
            Text(panel, p, v, "remaining", "Данные игрока загружаются…");
            Text(panel, p, v, "rankName", "");
            Text(panel, p, v, prefix + "IconRating", "");
            Variant(panel, p, v, prefix + "Icon", "");
            Variant(panel, p, v, prefix + "Fill", "step-0");
            if (panel == menu) Text(menu, p, v, "xpLeft", "");
            return;
        }
        var rank = Rank(v, stats.Points);
        bool premier = Premier(v);
        string unit = premier ? "" : " XP";
        Text(panel, p, v, "points", N(stats.Points) + (rank.Next is { } next ? " / " + N(next) : "") + unit);
        string until = "До повышения";
        if (panel == menu) {
            Text(menu, p, v, "eyebrow", premier ? "МОЙ РЕЙТИНГ" : "МОЁ ЗВАНИЕ");
            if (!premier && rank.Next is int nextThreshold) until = "До «" + Rank(v, nextThreshold).Name + "»";
        }
        string left = rank.Next is int target ? N(target - stats.Points) + unit : "";
        string remaining = rank.Next == null ? "Высшее звание" : until + " — ещё";
        if (panel == menu) Text(menu, p, v, "xpLeft", left);
        else if (left.Length != 0) remaining += " " + left;
        Text(panel, p, v, "remaining", remaining);
        Text(panel, p, v, "rankName", rank.Name);
        Text(panel, p, v, prefix + "IconRating", premier ? N(stats.Points) : rank.Icon.Length == 0 ? "◇" : "");
        Variant(panel, p, v, prefix + "Icon", rank.Icon);
        int step = rank.Next is { } upper ? (int)Math.Clamp(20L * (stats.Points - rank.Min) / Math.Max(1L, (long)upper - rank.Min), 0, 20) : 20;
        Variant(panel, p, v, prefix + "Fill", "step-" + step);
    }
    private void ShowBar(CCSPlayerController p, Viewer v)
    {
        if (v.Screen.Length != 0) return;
        if (!bar.IsOpenFor(p)) { bar.Open(p); Forget(v, bar); }
        if (bar.IsOpenFor(p)) PaintProgress(bar, p, v, "Progress");
    }
    private void PointsChanged(CCSPlayerController p, int old, int now)
    {
        // Core emits synchronously for its active player. Disconnect removes the slot.
        // Reading the native SteamID here allocates even when the update is invisible.
        if (!viewers.TryGetValue(p.Slot, out var v)) return;
        if (now > old && v.Screen.Length == 0 && !v.ResetInProgress && v.PrefsReady && v.Prefs.Promotion && !Config.ExternalPromotion &&
            RankIndex(v, old) < RankIndex(v, now) && p.SteamID == v.Steam) Promote(p, v, now);
        ScheduleProgress(v);
    }
    private void Promote(CCSPlayerController p, Viewer v, int now)
    {
        var rank = Rank(v, now);
        toast.Open(p);
        if (!toast.IsOpenFor(p)) return;
        Variant(toast, p, v, "PromotionIcon", rank.Icon);
        Text(toast, p, v, "PromotionIconRating", Premier(v) ? N(now) : rank.Icon.Length == 0 ? "◇" : "");
        Text(toast, p, v, "promotion", rank.Name);
        int revision = ++v.ToastVersion;
        AddTimer(3f, () =>
        {
            if (revision == v.ToastVersion && Resolve(v) is { } current) toast.Close(current);
        });
    }
    private void ScheduleProgress(Viewer v)
    {
        if (v.PendingPaint || (v.Screen is not ("home" or "stats") && (v.Screen.Length != 0 || !v.Prefs.Progress))) return;
        v.PendingPaint = true;
        QueueProgress(v);
    }
    // Keep timer closure allocation outside the closed/clean hot path.
    private void QueueProgress(Viewer v)
    {
        AddTimer(.25f, () =>
        {
            v.PendingPaint = false;
            if (Resolve(v) is not { } p) return;
            if (v.Prefs.Progress) ShowBar(p, v);
            if (v.Screen == "home") PaintProgress(menu, p, v, "Hero");
            else if (v.Screen == "stats") DrawStats(p, v);
        });
    }
    private void SetSection(CCSPlayerController p, Viewer v, string section) =>
        Text(menu, p, v, "section", "4ill.ru  ·  " + section);

    private void Begin(CCSPlayerController p, Viewer v, string screen)
    {
        v.Version++; v.Screen = screen; v.Page = 0; v.Rows.Clear(); v.Busy = false; v.ConfirmAction=null;
        v.LastStats = null;
        v.Controls.Clear();
        foreach (var id in new[] { "ranks_commit", "ranks_cancel", "Metrics", "BoardTop", "board_self", "PageNumber" })
            Show(p, v, id, false);
        Variant(menu, p, v, "RanksWindow", screen switch { "board" => "wide", "info" => "awardRules", _ => "" });
        Show(p, v, "ranks_back", screen != "home");
        SetSection(p, v, screen is "admin" or "targets" or "target" or "confirm" ? "Управление" : "Рейтинг игроков");
        Text(menu, p, v, "serverName", "●  " + Server.MapName + (Config.ServerId > 0 ? "  #" + Config.ServerId : ""));
        Show(p, v, "RanksHome", screen == "home");
        Show(p, v, "RanksPage", screen != "home");
        Show(p, v, "ranks_admin", screen == "home" && v.Context?.Level >= 4);
    }
    private void Page(CCSPlayerController p, Viewer v, string screen, string title, string description, params Row[] rows)
    {
        Begin(p, v, screen);
        Text(menu, p, v, "title", title); Text(menu, p, v, "description", description);
        Show(p, v, "PageDescription", description.Length > 0);
        foreach (var row in rows) {
            if (row.Confirm) {
                v.ConfirmAction=row.Click;
                Text(menu,p,v,"commitLabel",row.Text);
                Show(p,v,"ranks_commit",true);
            } else if (row.Text == "Отмена" && row.Click is { } cancel && rows.Any(item => item.Confirm)) {
                v.Controls["ranks_cancel"] = cancel;
                Show(p, v, "ranks_cancel", true);
            } else v.Rows.Add(row);
        }
        DrawRows(p, v);
    }
    private void DrawRows(CCSPlayerController p, Viewer v)
    {
        int pages = Math.Max(1, (v.Rows.Count + 9) / 10);
        Show(p, v, "ranks_prev", v.Page > 0);
        Show(p, v, "ranks_next", v.Page + 1 < pages);
        Show(p, v, "PageNumber", pages > 1);
        if (pages > 1) Text(menu, p, v, "pageNumber", $"{v.Page + 1} / {pages}");
        for (int i = 0; i < 10; i++)
        {
            int index = v.Page * 10 + i;
            bool show = index < v.Rows.Count;
            Show(p, v, "ranks_row" + i, show);
            if (!show) continue;
            var row = v.Rows[index];
            string id = "ranks_row" + i;
            var entry = row.Source?.Entry;
            Variant(menu, p, v, id, entry != null ? (entry.Mine ? "ownBoardRow" : "boardRow")
                : row.Switch is bool enabled ? (enabled ? "switchOn" : "switchOff")
                : row.Danger ? "danger" : row.Click == null ? "readOnly" : "");
            if (entry != null) {
                Text(menu, p, v, "place" + i, entry.Place);
                Text(menu, p, v, "name" + i, entry.Name + (entry.Mine ? " · Вы" : ""));
                Text(menu, p, v, "Badge" + i, string.IsNullOrEmpty(row.Icon) ? row.Rating ?? "" : "");
                Text(menu, p, v, "Kd" + i, entry.Kd ?? "");
                Text(menu, p, v, "Time" + i, entry.Time ?? "");
                Text(menu, p, v, "Visit" + i, entry.Visit ?? "");
            } else Text(menu, p, v, "row" + i, row.Text);
            Text(menu, p, v, "RowIcon" + i + "Rating", row.Icon?.StartsWith("competitive", StringComparison.Ordinal) == true || (entry != null && string.IsNullOrEmpty(row.Icon)) ? "" : row.Rating ?? "");
            Variant(menu, p, v, "RowIcon" + i, row.Icon ?? "");
        }
    }
    private const string MonthlyNotice = "1-го числа каждого месяца игроки с 30 000 опыта и больше теряют 10% опыта.";
    private void Home(CCSPlayerController p, Viewer v)
    {
        Begin(p, v, "home");
        DrawRows(p, v); PaintProgress(menu, p, v, "Hero");
        InfoLabel(p, v);
        // The site uses the same mode policy as the monthly job. Never query it on an XP event.
        Show(p, v, "ranks_admin", false);
        if (!site.Configured) return;
        Request(v, HudSite.Screen("context"), (current, data) =>
        {
            v.Context = data;
            InfoLabel(current, v);
            Show(current, v, "ranks_admin", data.Level >= 4);
            PaintProgress(menu, current, v, "Hero");
        }, quiet: true);
    }
    private void Navigate(CCSPlayerController p, Viewer v, string destination)
    {
        v.Back.Push(() => Home(p, v));
        switch (destination)
        {
            case "stats": Stats(p, v); break;
            case "ladder": Ladder(p, v); break;
            case "info": AwardInfo(p, v); break;
            case "prefs": Preferences(p, v); break;
            case "leaders": Remote(p, v, HudSite.Screen("leaders")); break;
            case "reset": ResetPage(p, v); break;
            case "admin": Admin(p, v); break;
        }
    }
    private void Ladder(CCSPlayerController p, Viewer v)
    {
        int xp = api.Read(p)?.Points ?? 0;
        var mine = Rank(v, xp);
        var thresholds = Premier(v) ? Enumerable.Range(0, 7).Select(i => (Required: i * 5000, Name: "Premier", Level: i)) : api.Thresholds.AsEnumerable();
        Page(p, v, "ladder", "Все звания", "", thresholds.Select(r => new Row(Rank(v, r.Required).Name + "  ·  " + N(r.Required) + " XP" + (r.Level == mine.Index ? "  ·  Вы" : ""),
            Icon: Rank(v, r.Required).Icon, Rating: Premier(v) ? N(r.Required) : "")).ToArray());
    }
    private void Stats(CCSPlayerController p, Viewer v)
    {
        v.Standing = site.Configured ? "Загрузка…" : "—";
        Page(p, v, "stats", "Моя статистика", "Данные игрока загружаются…");
        DrawStats(p, v);
        if (site.Configured) Request(v, HudSite.Screen("standing"), (current, data) =>
        {
            v.Standing = data.Place is int place && data.Population is int total ? $"#{N(place)} / {N(total)}" : "Вне рейтинга";
            if (v.LastStats != null) Text(menu, current, v, "metricValue1", v.Standing);
        }, unavailable: () =>
        {
            v.Standing = "Недоступно";
            if (Resolve(v) is { } current && v.LastStats != null) Text(menu, current, v, "metricValue1", v.Standing);
        });
    }
    private void DrawStats(CCSPlayerController p, Viewer v)
    {
        if (api.Read(p) is not { } s) return;
        var old = v.LastStats;
        v.LastStats = s;
        if (old == null)
        {
            if (hits != null) v.Rows.Add(new("Попадания и урон", () => HitDetails(p, v)));
            if (api.ResetEnabled) v.Rows.Add(new("Полный сброс статистики", () => { v.Back.Push(() => Stats(p, v)); ResetPage(p, v); }, Danger: true));
            DrawRows(p, v);
            Metrics(p, v, ("Опыт", ""), ("Место на сервере", v.Standing), ("До повышения", ""),
                ("Выстрелы", ""), ("Попадания", ""), ("Убийства", ""), ("Смерти", ""), ("Помощь", ""),
                ("В голову", ""), ("K/D", ""), ("Победы / поражения", ""), ("В игре", ""));
        }
        if (old?.Points != s.Points)
        {
            var rank = Rank(v, s.Points);
            Text(menu, p, v, "description", rank.Name);
            Text(menu, p, v, "metricValue0", N(s.Points));
            Text(menu, p, v, "metricValue2", rank.Next is int upper ? N(upper - s.Points) : "Высшее звание");
        }
        if (old?.Shots != s.Shots) Text(menu, p, v, "metricValue3", N(s.Shots));
        if (old?.Hits != s.Hits) Text(menu, p, v, "metricValue4", N(s.Hits));
        if (old?.Kills != s.Kills) Text(menu, p, v, "metricValue5", N(s.Kills));
        if (old?.Deaths != s.Deaths) Text(menu, p, v, "metricValue6", N(s.Deaths));
        if (old?.Assists != s.Assists) Text(menu, p, v, "metricValue7", N(s.Assists));
        if (old?.Headshots != s.Headshots || old.Kills != s.Kills)
            Text(menu, p, v, "metricValue8", N(s.Headshots) + " · " + (s.Kills == 0 ? 0 : Math.Round(100d * s.Headshots / s.Kills)) + "%");
        if (old?.Kills != s.Kills || old.Deaths != s.Deaths)
            Text(menu, p, v, "metricValue9", ((double)s.Kills / Math.Max(1, s.Deaths)).ToString("0.00", Russian));
        if (old?.Wins != s.Wins || old.Losses != s.Losses) Text(menu, p, v, "metricValue10", N(s.Wins) + " / " + N(s.Losses));
        if (old?.Seconds / 60 != s.Seconds / 60) Text(menu, p, v, "metricValue11", N(s.Seconds / 3600) + " ч " + s.Seconds / 60 % 60 + " мин");
    }
    private void HitDetails(CCSPlayerController p, Viewer v)
    {
        v.Back.Push(() => Stats(p, v));
        var detail = hits?.ReadHits(p);
        Page(p, v, "hits", "Попадания и урон", detail == null ? "Данные о попаданиях пока недоступны." : "");
        if (detail == null) return;
        string[] names = ["Голова", "Грудь", "Живот", "Левая рука", "Правая рука", "Левая нога", "Правая нога", "Шея", "Урон здоровью", "Урон броне"];
        Metrics(p, v, names.Zip(detail, (name, num) => (name, N(num))).ToArray());
    }
    private void Metrics(CCSPlayerController p, Viewer v, params (string Key, string Value)[] items)
    {
        Show(p, v, "Metrics", true);
        for (int line = 0; line < 4; line++) Show(p, v, "MetricLine" + line, line * 3 < items.Length);
        for (int i = 0; i < 12; i++) Show(p, v, "Metric" + i, i < items.Length);
        for (int i = 0; i < items.Length; i++)
        {
            Text(menu, p, v, "metricKey" + i, items[i].Key);
            Text(menu, p, v, "metricValue" + i, items[i].Value);
        }
    }
    private void Preferences(CCSPlayerController p, Viewer v)
    {
        void Toggle(bool progress)
        {
            if (!v.PrefsReady) return;
            SavePreferences(v, progress ? v.Prefs with { Progress = !v.Prefs.Progress } : v.Prefs with { Promotion = !v.Prefs.Promotion });
            if (progress)
            {
                if (v.Prefs.Progress) ShowBar(p, v); else bar.Close(p);
            }
            Preferences(p, v);
        }
        void ChangeXpPreference(bool chat)
        {
            if (!v.PrefsReady) return;
            SavePreferences(v, chat ? v.Prefs with { XpChat = !v.Prefs.XpChat } : v.Prefs with { XpPopup = !v.Prefs.XpPopup });
            Preferences(p, v);
        }
        var rows = new List<Row>();
        if (!Config.ExternalPromotion)
            rows.Add(new("Показывать повышение", () => Toggle(false), Switch: v.Prefs.Promotion));
        rows.Add(new("Показывать прогресс в бою", () => Toggle(true), Switch: v.Prefs.Progress));
        if (feed != null) {
            rows.Add(new("Начисления XP в чате", () => ChangeXpPreference(true), Switch: v.Prefs.XpChat));
            rows.Add(new("Начисления XP внизу экрана", () => ChangeXpPreference(false), Switch: v.Prefs.XpPopup));
        }
        if (api.ResetEnabled) rows.Add(new("Полный сброс статистики", () => {
            v.Back.Push(() => Preferences(p, v));
            ResetPage(p, v);
        }, Danger: true));
        Page(p, v, "prefs", "Настройки", v.PrefsReady ? "" : "Загрузка настроек…", rows.ToArray());
    }
}
