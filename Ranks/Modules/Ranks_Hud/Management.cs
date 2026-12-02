using System.Text.Json.Nodes;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using PanoramaManager;
using Microsoft.Extensions.Logging;

namespace RanksHud;

public sealed partial class RanksHud
{
    private void Request(Viewer v, JsonObject query, Action<CCSPlayerController, SitePage> done, bool quiet = false, Action? unavailable = null)
    {
        int version = v.Version;
        string session = v.Session;
        ulong steam = v.Steam;
        _ = Task.Run(async () =>
        {
            SitePage? data = null; string? error = null;
            try { data = await site.Read(steam, session, query); }
            catch (Exception ex)
            {
                Logger.LogDebug("Rank HUD site request failed ({Type})", ex.GetType().Name);
                error = ex is InvalidOperationException ? ex.Message : "Сайт недоступен. Проверьте состояние операции перед повтором.";
            }
            if (!running) return;
            Server.NextFrame(() =>
            {
                if (Resolve(v) is not { } p || v.Version != version || v.Screen.Length == 0) return;
                v.Busy = false;
                if (data != null) done(p, data);
                else if (unavailable != null) unavailable();
                else if (!quiet && query["screen"]?.ToString() == "founder")
                    Page(p, v, "error", "Нет ответа от сайта", error ?? "Ошибка сайта.",
                        new Row("Проверить состояние", () => Remote(p, v, HudSite.Screen("founder"))));
                else if (!quiet) Page(p, v, "error", "Данные недоступны", error ?? "Ошибка сайта.");
            });
        });
    }
    private void Remote(CCSPlayerController p, Viewer v, JsonObject query)
    {
        if (query["screen"]?.ToString() == "founder") v.FounderOpened = true;
        Page(p, v, "remote", "Загрузка…", "");
        v.Busy = true;
        Request(v, query, (current, data) =>
        {
            var rows = (data.Rows ?? []).Select(row => new Row(row.Label, () =>
            {
                if (row.Next is { } next && next.ContainsKey("screen"))
                {
                    void Submit(JsonObject q)
                    {
                        // Back reopens read-only views. A wizard state is always re-read from the site.
                        var parent = query["screen"]?.ToString() == "founder" ? HudSite.Screen("founder") : query;
                        v.Back.Push(() => Remote(current, v, parent)); Remote(current, v, q);
                    }
                    if (!string.IsNullOrEmpty(row.Prompt)) Prompt(current, v, row.Prompt, value =>
                    {
                        var copy = next.DeepClone().AsObject(); copy["value"] = value; Submit(copy);
                    });
                    else Submit(next);
                }
                else if (row.Command == "renew_founder_session")
                {
                    Page(current,v,"pair","Новая привязка","Завершаем предыдущую привязку…");
                    v.Busy=true;
                    Request(v,HudSite.Screen("disconnect"),(active,_)=>{
                        v.Session=Guid.NewGuid().ToString("N");
                        Remote(active,v,HudSite.Screen("founder"));
                    });
                }
                else if (row.Command == "replay")
                {
                    if (!string.Equals(row.Map, Server.MapName, StringComparison.OrdinalIgnoreCase))
                    {
                        current.PrintToChat(" [BHop] Эта запись доступна на карте " + row.Map + "."); return;
                    }
                    menu.Close(current);
                    current.ExecuteClientCommandFromServer("css_replay");
                }
                else if (!string.IsNullOrEmpty(row.Link) && site.Link(row.Link) is { } url)
                {
                    v.Back.Push(() => Remote(current, v, query));
                    Page(current, v, "link", row.Label, url, new Row("Отправить ссылку в личный чат", () =>
                    {
                        current.PrintToChat(" [Рейтинг] " + url);
                        Text(menu, current, v, "description", url + "\nСсылка отправлена в личный чат.");
                    }));
                }
                else if (row.Label.Length > 50)
                {
                    v.Back.Push(() => Remote(current, v, query)); Page(current, v, "detail", "Подробнее", row.Label);
                }
            }, ValidIcon(row.Icon), row.Rating, row.Next?["execute"]?.ToString()=="1" || row.Next?["unlink"]?.ToString()=="confirm", Source:row)).ToArray();
            if (data.Board is { } board) {
                DrawBoard(current, v, query, board, rows);
                return;
            }
            Page(current, v, "remote", data.Title ?? "Лидеры", data.Description ?? "", rows);
            if (query["screen"]?.ToString() == "founder") SetSection(current, v, "Сезоны рейтинга");
        });
    }
    private static string ValidIcon(string? icon)
    {
        if (icon == null) return "";
        if (icon.StartsWith("competitive", StringComparison.Ordinal) && int.TryParse(icon.AsSpan(11), out int level) && level is >= 1 and <= 18) return icon;
        if (icon.StartsWith("premier", StringComparison.Ordinal) && int.TryParse(icon.AsSpan(7), out int tier) && tier is >= 0 and <= 30 && tier % 5 == 0) return icon;
        return "";
    }
    private void Prompt(CCSPlayerController p, Viewer v, string hint, Action<string> done)
    {
        int version = v.Version;
        menu.PromptText(p, new TextPrompt
        {
            Variable = "input",
            Hint = hint + " · отмена: !cancel",
            MaxLength = 160,
            CancelWord = "!cancel",
            TimeoutSeconds = 45,
            OnResult = result =>
            {
                if (Resolve(v) != null && version == v.Version && result.Outcome == TextPromptOutcome.Submitted)
                    done(result.Text.Trim());
            }
        });
    }
    private void ResetPage(CCSPlayerController p, Viewer v)
    {
        if (!api.ResetEnabled) { Page(p, v, "reset", "Сброс статистики", "Сброс отключён на этом сервере."); return; }
        Page(p, v, "reset", "Сбросить всю статистику?", "Обнулятся боевые показатели, раунды, время игры и попадания этого режима. Останется " + N(api.InitialPoints) + " XP.",
            new Row("Сбросить мою статистику", () =>
            {
                v.Busy = true;
                var q = HudSite.Screen("reset"); q["target"] = v.Steam.ToString();
                Request(v, q, (current, _) =>
                {
                    if (!api.ResetEnabled) { ResetPage(current, v); return; }
                    Page(current, v, "saving", "Сохраняем сброс…", "");
                    int version = v.Version;
                    if (!api.Reset(current, ok =>
                    {
                        if (Resolve(v) is { } active && v.Version == version)
                            Page(active, v, "result", ok ? "Статистика сброшена" : "Сохранение не подтверждено", ok ? N(api.InitialPoints) + " XP" : "Проверьте статистику.");
                    })) Page(current, v, "result", "Сброс недоступен", "Данные игрока изменились.");
                });
            }, Confirm:true), new Row("Отмена", () => {
                if (v.Back.TryPop(out var previous)) previous(); else Home(p, v);
            }));
    }
    private void Admin(CCSPlayerController p, Viewer v)
    {
        Page(p, v, "admin", "Управление", "Проверяем права…");
        Request(v, HudSite.Screen("authorize"), (current, data) =>
        {
            if (data.Level < 4) { Page(current, v, "admin", "Доступ закрыт", "Управление опытом доступно кураторам и выше."); return; }
            var rows = new List<Row>();
            if (data.CanMutate) rows.Add(new("Опыт игроков", () => { v.Back.Push(() => Admin(current, v)); Targets(current, v, ""); }));
            if (data.Level == 6) rows.Add(new("Управление сезонами", () => { v.Back.Push(() => Admin(current, v)); Remote(current, v, HudSite.Screen("founder")); }));
            Page(current, v, "admin", "Управление", data.CanMutate ? "" : "Изменение опыта закрыто правилами сезона.", rows.ToArray());
        });
    }
    private void Targets(CCSPlayerController p, Viewer v, string search)
    {
        var rows = new List<Row> { new("Найти игрока", () => Prompt(p, v, "Введите ник или SteamID", value => Targets(p, v, value))) };
        foreach (var target in Utilities.GetPlayers().Where(t => t.IsValid && !t.IsBot && (t.PlayerName.Contains(search, StringComparison.OrdinalIgnoreCase) || t.SteamID.ToString().Contains(search))))
        {
            if (Find(target) is not { } subject) continue;
            rows.Add(new(target.PlayerName, () => { v.Back.Push(() => Targets(p, v, search)); Target(p, v, subject); }));
        }
        Page(p, v, "targets", "Игроки онлайн", search, rows.ToArray());
    }
    private bool CommandAdjustment(CCSPlayerController p, CCSPlayerController target, int delta)
    {
        if (Find(target) is not { } subject || !Open(p, "home") || Find(p) is not { } v) return false;
        Page(p, v, "authorizing", "Проверяем права…", "");
        Request(v, HudSite.Screen("authorize"), (current, data) =>
        {
            if (data.Level < 4 || !data.CanMutate) { Page(current, v, "admin", "Доступ закрыт", ""); return; }
            Confirm(current, v, subject, delta);
        });
        return true;
    }
    private void Target(CCSPlayerController p, Viewer v, Viewer subject)
    {
        if (Resolve(subject) is not { } t || api.Read(t) is not { } stats) { Page(p, v, "gone", "Игрок вышел", "Выберите игрока заново."); return; }
        void Amount(int sign) => Prompt(p, v, "Введите положительное целое число XP", value =>
        {
            if (int.TryParse(value, out int n) && n > 0) Confirm(p, v, subject, sign * n);
            else { p.PrintToChat(" [Рейтинг] Нужна положительная целая сумма."); Target(p, v, subject); }
        });
        Page(p, v, "target", t.PlayerName, N(stats.Points) + " XP  ·  " + subject.Steam,
            new Row("Выдать опыт", () => Amount(1)), new Row("Снять опыт", () => Amount(-1)));
    }
    private void Confirm(CCSPlayerController p, Viewer v, Viewer subject, int delta)
    {
        if (Resolve(subject) is not { } t || api.Read(t) is not { } s) { Page(p, v, "gone", "Игрок вышел", ""); return; }
        long after = (long)s.Points + delta;
        if (after < 0 || after > int.MaxValue || delta == 0) { p.PrintToChat(" [Рейтинг] Итог выходит за пределы допустимого опыта."); Target(p, v, subject); return; }
        Page(p, v, "confirm", delta > 0 ? "Подтвердить выдачу" : "Подтвердить снятие", t.PlayerName + " · " + subject.Steam,
            new Row("Подтвердить", () =>
            {
                v.Busy = true;
                var q = HudSite.Screen("adjust"); q["target"] = subject.Steam.ToString(); q["expected"] = s.Points; q["delta"] = delta;
                Request(v, q, (current, _) =>
                {
                    if (Resolve(subject) is not { } target || !api.Adjust(target, s.Points, delta))
                    {
                        current.PrintToChat(" [Рейтинг] Данные игрока изменились."); Target(current, v, subject); return;
                    }
                    Page(current, v, "result", "Опыт изменён", target.PlayerName + "  ·  " + N(after) + " XP");
                });
            }, Confirm:true), new Row("Отмена", () => Target(p, v, subject)));
        Metrics(p, v, ("Сейчас", N(s.Points)), ("Изменение", (delta > 0 ? "+" : "−") + N(Math.Abs((long)delta))), ("Станет", N(after)));
    }
}
