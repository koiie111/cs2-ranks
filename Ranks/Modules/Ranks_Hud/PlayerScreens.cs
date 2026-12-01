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
            return (tier, tier * 5000, tier == 6 ? null : (tier + 1) * 5000, "Premier", "premier" + (tier * 5));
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
        if (stats == null) return;
        var rank = Rank(v, stats.Points);
        bool premier = Premier(v);
        string unit = premier ? "" : " XP";
        Text(panel, p, v, "points", N(stats.Points) + (rank.Next is { } next ? " / " + N(next) : "") + unit);
        Text(panel, p, v, "remaining", rank.Next is { } target ? "До повышения — ещё " + N(target - stats.Points) + unit : "Высшее звание");
        Text(panel, p, v, "rankName", rank.Name);
        Text(panel, p, v, prefix + "IconRating", premier ? N(stats.Points) : rank.Icon.Length == 0 ? "◇" : "");
        Variant(panel, p, v, prefix + "Icon", rank.Icon);
        int step = rank.Next is { } upper ? (int)Math.Clamp(20L * (stats.Points - rank.Min) / Math.Max(1L, (long)upper - rank.Min), 0, 20) : 20;
        Variant(panel, p, v, prefix + "Fill", "step-" + step);
    }
    private void ShowBar(CCSPlayerController p, Viewer v)
    {
        if (!bar.IsOpenFor(p)) { bar.Open(p); Forget(v, bar); }
        if (bar.IsOpenFor(p)) PaintProgress(bar, p, v, "Progress");
    }
    private void PointsChanged(CCSPlayerController p, int old, int now)
    {
        // Core emits synchronously for its active player. Disconnect removes the slot.
        // Reading the native SteamID here allocates even when the update is invisible.
        if (!viewers.TryGetValue(p.Slot, out var v)) return;
        if (now > old && !v.ResetInProgress && v.PrefsReady && v.Prefs.Promotion && !Config.ExternalPromotion &&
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
        if (v.PendingPaint || (!v.Prefs.Progress && v.Screen is not ("home" or "stats"))) return;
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
    private void Begin(CCSPlayerController p, Viewer v, string screen)
    {
        v.Version++; v.Screen = screen; v.Page = 0; v.Rows.Clear(); v.Busy = false; v.ConfirmAction=null;
        Show(p,v,"ranks_commit",false);
        Show(p, v, "RanksHome", screen == "home");
        Show(p, v, "RanksPage", screen != "home");
        Show(p, v, "ranks_admin", screen == "home" && v.Context?.Level >= 4);
    }
    private void Page(CCSPlayerController p, Viewer v, string screen, string title, string description, params Row[] rows)
    {
        Begin(p, v, screen);
        Text(menu, p, v, "title", title); Text(menu, p, v, "description", description);
        foreach (var row in rows) {
            if (row.Confirm) {
                v.ConfirmAction=row.Click;
                Text(menu,p,v,"commitLabel",row.Text);
                Show(p,v,"ranks_commit",true);
            } else v.Rows.Add(row);
        }
        DrawRows(p, v);
    }
    private void DrawRows(CCSPlayerController p, Viewer v)
    {
        Show(p, v, "ranks_prev", v.Page > 0);
        Show(p, v, "ranks_next", (v.Page + 1) * 10 < v.Rows.Count);
        for (int i = 0; i < 10; i++)
        {
            int index = v.Page * 10 + i;
            bool show = index < v.Rows.Count;
            Show(p, v, "ranks_row" + i, show);
            if (!show) continue;
            var row = v.Rows[index];
            Text(menu, p, v, "row" + i, row.Text);
            Text(menu, p, v, "RowIcon" + i + "Rating", row.Icon?.StartsWith("competitive", StringComparison.Ordinal) == true ? "" : row.Rating ?? "");
            Variant(menu, p, v, "RowIcon" + i, row.Icon ?? "");
        }
    }
    private const string MonthlyNotice = "1-го числа каждого месяца игроки с 30 000 опыта и больше теряют 10% опыта.";
    private void Home(CCSPlayerController p, Viewer v)
    {
        Begin(p, v, "home");
        DrawRows(p, v); PaintProgress(menu, p, v, "Hero");
        // The site uses the same mode policy as the monthly job. Never query it on an XP event.
        Show(p, v, "ranks_admin", false);
        if (!site.Configured) return;
        Request(v, HudSite.Screen("context"), (current, data) =>
        {
            v.Context = data;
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
        DrawStats(p,v);
        if (!site.Configured) return;
        Request(v,HudSite.Screen("standing"),(current,data)=>{
            v.Standing=data.Population is int total
                ? (data.Place is int place ? "Место #"+N(place)+" из "+N(total) : "Вне рейтинга · игроков "+N(total))
                : "Место в рейтинге";
            DrawStats(current,v);
        },quiet:true);
    }
    private void DrawStats(CCSPlayerController p, Viewer v)
    {
        if (api.Read(p) is not { } s) { Page(p, v, "stats", "Моя статистика", "Данные игрока загружаются."); return; }
        var rank = Rank(v, s.Points);
        var rows = new List<Row>{
            new(rank.Name+"  ·  "+N(s.Points)+" XP  ·  "+(rank.Next is {} next ? "следующий порог "+N(next):"Высшее звание"),Icon:rank.Icon),
            new("Убийства "+N(s.Kills)+"  ·  смерти "+N(s.Deaths)+"  ·  помощь "+N(s.Assists)),
            new("В голову "+N(s.Headshots)+" ("+(s.Kills==0?0:Math.Round(100d*s.Headshots/s.Kills))+"%)  ·  K/D "+((double)s.Kills/Math.Max(1,s.Deaths)).ToString("0.00",Russian)),
            new("Выстрелы "+N(s.Shots)+"  ·  попадания "+N(s.Hits)),
            new("Раунды  ·  побед "+N(s.Wins)+"  ·  поражений "+N(s.Losses)),
            new("В игре "+N(s.Seconds/3600)+" ч "+s.Seconds/60%60+" мин"),
            new(v.Standing,()=>{v.Back.Push(()=>Stats(p,v)); Remote(p,v,HudSite.Screen("self"));})
        };
        if (hits?.ReadHits(p) is { } detail) rows.Add(new("Попадания и урон", () =>
        {
            v.Back.Push(() => Stats(p, v));
            string[] names = ["Голова", "Грудь", "Живот", "Левая рука", "Правая рука", "Левая нога", "Правая нога", "Шея", "Урон здоровью", "Урон броне"];
            Page(p, v, "hits", "Попадания и урон", "", names.Zip(detail, (name, num) => new Row(name + "  ·  " + N(num))).ToArray());
        }));
        if (api.ResetEnabled) rows.Add(new("Полный сброс статистики", () => { v.Back.Push(() => Stats(p, v)); ResetPage(p, v); }));
        if (v.Screen=="stats") {
            v.Rows.Clear(); v.Rows.AddRange(rows);
            Text(menu,p,v,"description","");
            DrawRows(p,v);
        } else Page(p, v, "stats", "Моя статистика", "", rows.ToArray());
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
        Page(p, v, "prefs", "Настройки", v.PrefsReady ? "" : "Загрузка настроек…",
            new Row("Показывать повышение  ·  " + (Config.ExternalPromotion ? "уведомления DM" : v.Prefs.Promotion ? "Вкл" : "Выкл"), Config.ExternalPromotion ? null : () => Toggle(false)),
            new Row("Показывать прогресс в бою  ·  " + (v.Prefs.Progress ? "Вкл" : "Выкл"), () => Toggle(true)),
            new Row("Дополнения сервера", () => { menu.Close(p); p.ExecuteClientCommandFromServer("css_lvllegacy"); }));
    }
}
