using CounterStrikeSharp.API.Core;
using RanksApi;

namespace Ranks;

public partial class Ranks : IRanksExperienceFeed
{
    public Action<CCSPlayerController, int, string?, string?>? GameplayAward { get; set; }

    public IReadOnlyList<string> ReadAwardRules()
    {
        var events = Config.Events;
        var death = events.EventPlayerDeath;
        var extra = events.Additionally;
        var rows = new List<string>();
        void Rule(string name, int amount)
        {
            if (amount != 0) rows.Add($"{name}   {amount:+#;-#;0} XP");
        }

        if (!RanksEnable.Value) rows.Add("Начисление опыта сейчас выключено.");
        rows.Add(Config.MinPlayers > 0 ? $"После разминки · минимум игроков: {Config.MinPlayers}." : "Опыт начисляется после разминки.");
        if (Config.TypeStatistics == 1) {
            rows.Add("Убийство: зависит от опыта соперника и вашего опыта, минимум +1 XP.");
            rows.Add($"Смерть: опыт за убийство × {Config.KillCoefficient:G}, минимум 1 XP потери.");
        } else {
            Rule("Убийство", death.Kills);
            Rule("Смерть", death.Deaths);
        }
        Rule("Помощь", death.Assists);
        if (!Config.TeamKillAllowed) Rule("Убийство союзника", death.KillingAnAlly);
        Rule("Самоубийство", death.Suicide);
        Rule("В голову", extra.Headshot);
        Rule("Без прицела", extra.Noscope);
        Rule("В ослеплении", extra.Attackerblind);
        Rule("Через дым", extra.Thrusmoke);
        Rule("Через стену", extra.Penetrated);
        foreach (var (weapon, amount) in Config.Weapon) Rule("Бонус за " + weapon, amount);
        Rule("Победа в раунде", events.EventRoundEnd.Winner);
        Rule("Поражение в раунде", events.EventRoundEnd.Loser);
        Rule("Лучший игрок раунда", events.EventRoundMvp);
        Rule("Подбор бомбы", events.EventPlayerBomb.PickUpBomb);
        Rule("Сброс бомбы", events.EventPlayerBomb.DroppedBomb);
        Rule("Установка бомбы", events.EventPlayerBomb.PlantedBomb);
        Rule("Обезвреживание", events.EventPlayerBomb.DefusedBomb);
        return rows;
    }
}
