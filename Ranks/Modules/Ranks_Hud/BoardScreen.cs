using System.Text.Json.Nodes;
using CounterStrikeSharp.API.Core;

namespace RanksHud;

public sealed partial class RanksHud
{
    private static string OwnPlaceText(string label)
    {
        const string prefix = "Вы · #";
        if (!label.StartsWith(prefix, StringComparison.Ordinal)) return label;

        var place = label.AsSpan(prefix.Length);
        int separator = place.IndexOf(' ');
        if (separator >= 0) place = place[..separator];
        return int.TryParse(place, out int position) && position > 0
            ? "Ваше место в рейтинге — #" + N(position)
            : "Ваше место: вне рейтинга";
    }

    private void DrawBoard(CCSPlayerController p, Viewer v, JsonObject query, BoardPage board, Row[] rows)
    {
        var tools = rows.FirstOrDefault(row => row.Source?.Next?["screen"]?.ToString() == "tools");
        var own = rows.FirstOrDefault(row => row.Source?.Next?["screen"]?.ToString() == "self");
        var entries = rows.Where(row => row.Source?.Entry != null || row.Source?.Next == null).ToArray();
        Page(p, v, "board", "Лидеры", "", entries);
        Show(p, v, "BoardTop", true);
        Text(menu, p, v, "filtermode", board.Mode);
        Text(menu, p, v, "filterperiod", board.Period);
        Text(menu, p, v, "filtertools", "Поиск и фильтры");
        Show(p, v, "board_tools", tools?.Click != null);

        void Pick(string screen)
        {
            var next = (tools?.Source?.Next ?? query).DeepClone().AsObject();
            next["screen"] = screen;
            next["type"] = board.Type;
            v.Back.Push(() => Remote(p, v, query));
            Remote(p, v, next);
        }
        v.Controls["board_mode"] = () => Pick("modes");
        v.Controls["board_period"] = () => Pick("seasons");
        if (tools?.Click != null) v.Controls["board_tools"] = tools.Click;
        if (own?.Click != null) {
            v.Controls["board_self"] = own.Click;
            Text(menu, p, v, "own", OwnPlaceText(own.Text));
            Show(p, v, "board_self", true);
        }

        string[] columns = board.Family switch {
            "bhop" => ["#", "Игрок", "Время", "Отставание", "Дата", "Повтор"],
            "bhoprating" => ["#", "Игрок", "Очки", "", "", ""],
            _ => ["#", "Игрок", "Звание", "K/D", "В игре", "Посл. игра"]
        };
        for (int i = 0; i < columns.Length; i++) Text(menu, p, v, "col" + i, columns[i]);
        var podium = rows.Where(row => row.Source?.Podium != null).Take(3).ToArray();
        for (int i = 0; i < 3; i++)
        {
            string id = "board_pod" + i;
            Show(p, v, id, i < podium.Length);
            if (i >= podium.Length) continue;
            var row = podium[i];
            var place = row.Source!.Podium!;
            Text(menu, p, v, "podPlace" + i, place.Place + " место");
            Text(menu, p, v, "podName" + i, place.Name);
            Variant(menu, p, v, "PodIcon" + i, row.Icon ?? "");
            Text(menu, p, v, "PodIcon" + i + "Rating",
                row.Icon?.StartsWith("competitive", StringComparison.Ordinal) == true ? "" : row.Rating ?? "");
            if (row.Click != null) v.Controls[id] = row.Click;
        }
        foreach (var (id, offset) in new[] { ("ranks_prev", -1), ("ranks_next", 1) })
        {
            var next = rows.FirstOrDefault(row => row.Source?.Entry == null && row.Source?.Podium == null &&
                row.Source?.Next?["screen"]?.ToString() is "leaders" or "bhoprating" &&
                row.Source.Next["page"]?.GetValue<int>() == board.Page + offset)?.Source?.Next;
            Show(p, v, id, next != null);
            if (next != null) v.Controls[id] = () => Remote(p, v, next);
        }
        Text(menu, p, v, "pageNumber", board.Page + " / " + board.Pages);
        Show(p, v, "PageNumber", true);
    }
}
