# Ranks HUD: локальные проверки 2026-12-01

## Реальные обработчики Core на LAN

База — PR #5, commit `7ae03d3`. Кандидат — незакоммиченный Core этой рабочей копии. Выполнено шесть независимых запусков `A/B/B/A/A/B`, по 3920 измерений после прогрева каждого запуска (11760 на вариант). Ryzen 9 7950X, Windows, CSS API 374 / .NET 10.0.3; плагины Core собраны net8.0 Release. Отдельная копия CS2: `E:/tmp/ranks-hud-perf-20261201/game`; LAN 27985, отдельный MySQL datadir на loopback 43318. Плагин QA вызывает настоящие обработчики на game thread с настоящим non-bot controller; события weapon_fire/hurt/suicide/round_end синтетические. Это не нагрузочный тест многопользовательского сервера. HUD при этой серии не установлен. Остальные программы не останавливались.

В таблице микросекунды; p95/p99 посчитаны nearest-rank по объединённым samples трёх запусков каждого варианта. Выделения — managed thread bytes внутри обработчика, включая CSS wrappers. Это не только overhead нового кода.

| Обработчик | samples/вариант | #5 p95 / p99 | кандидат p95 / p99 | #5 / кандидат B/call |
|---|---:|---:|---:|---:|
| weapon_fire, первый в QA tick | 960 | 16.2 / 23.2 | 16.4 / 22.1 | 872 / 872 |
| weapon_fire, повтор в том же tick | 4800 | 2.8 / 8.9 | 2.1 / 8.2 | 448 / 448 |
| player_hurt | 5760 | 2.6 / 9.1 | 2.6 / 8.9 | 480 / 480 |
| player_death, suicide | 96 | 12.1 / 28.2 | 9.9 / 12.8 | 888 / 888 |
| round_end | 96 | 16.2 / 26.2 | 15.6 / 20.6 | 3436 / 3436 |
| save timer, постановка в очередь | 48 | 34.9 / 45.9 | 34.9 / 46.4 | 648 / 625.5 |

У кандидата был единичный максимум hurt 109.1 мкс против 29.3 мкс базы; p99 практически совпадает. Различия малых samples save/round/death не доказывают ускорение. По этой серии заметной регрессии Core не обнаружено. SQL completion в время save timer не включён.

`CoreChecks` отдельно подтвердил: 108000 сравнений rank lookup, applied XP notification без подписчика — 0 B на 100000 вызовов, сохранение точного reset snapshot и корректный false при ошибке записи, продолжение очереди после ошибки. Это изолированные managed проверки, не доказательство нулевых выделений полного игрового обработчика.

## Фикстура fan-out

`python tools/perf/ranks-native/fanout_model.py` — детерминированная модель расписания, без CS2, native UI и HTTP. Вход: 0/1/24/48 viewers, 64 XP events/s/viewer, один ожидающий таймер 250 мс/viewer. В steady state верхняя граница repaint — соответственно 0/4/96/192 в секунду, одновременно ожидает не более одного таймера на viewer. При синхронном открытии 48 viewers или одновременном завершении задержанного открытия возможен burst 48 paints в одном tick. Это количество операций, не измеренная latency; 48 настоящих клиентов не запускались. Равномерное открытие уменьшает синхронизацию, но код не вводит глобальную очередь paint.

## Воспроизведение

`tools/perf/ranks-native/RankQa.csproj` — небольшой driver для выделенной LAN-копии. Он автоматически переводит собственного локального non-bot controller в команду, дожидается Core load, завершает warmup, прогревает 64 callback batches, затем вызывает настоящие обработчики. После выгрузки JSON посылает `quit` только своему listen server. Использовать исключительно disposable QA-копию: driver меняет игровой режим локальной карты и статистику тестовой базы.

1. Подготовить независимую LAN-копию с Metamod/CSS; не менять обычную установку. Для read-only VPK/бинарных файлов допустимы hard links, для `gameinfo.gi`, cfg, addons, plugins/shared/configs/logs нужны независимые копии. В каталоге QA создать `ranks-perf-qa.marker`.
2. Создать loopback-only MySQL с отдельным datadir и тестовой базой, настроить `configs/plugins/RanksCore/ranks.json`: `MinPlayers=1`, `ShowExperienceMessages=false`, `InitialExperiencePoints=500`, тестовая Connection и отдельная TableName; thresholds `None=0,QA=500,QA2=1000`.
3. Собрать baseline/current Release. В QA установить зависимости Core, lang и общий `shared/RanksApi/RanksApi.dll` кандидата. Собрать `dotnet build tools/perf/ranks-native/RankQa.csproj -c Release`; установить только `RankQa.dll` в `plugins/RankQa`.
4. Запустить:

```powershell
pwsh -NoProfile -File tools/perf/ranks-native/run.ps1 -QaRoot E:/tmp/ranks-hud-perf-20261201 -BaselineOutput E:/codex-worktrees/cs2-ranks-followup/Ranks/Ranks/bin/Release/net8.0 -CurrentOutput E:/codex-worktrees/cs2-ranks-hud-preview/Ranks/Ranks/bin/Release/net8.0
python tools/perf/ranks-native/summarize.py E:/tmp/ranks-hud-perf-20261201/results
```

Runner отказывается работать без marker, при занятом LAN порте или уже работающем целевом executable. При timeout завершает только собственный сохранённый PID с проверкой пути. После проверки завершить собственную MySQL через `mysqladmin --no-defaults --host=127.0.0.1 --port=43318 --user=root shutdown`; проверить отсутствие listeners. Сырые JSON текущего прогона находятся в `E:/tmp/ranks-hud-perf-20261201/results`.

`tools/perf/ranks-native/HudQa` — отдельный persistent driver для native HUD/визуальных проверок; не устанавливать вместе с `RankQa`. Команды через `plugins/HudQa/command.json`, например `{"id":"1","action":"open"}` — настоящий `css_ranks`; `screen` с value 0/1 — home/stats; `visual` — синтетические постоянные bar/toast; `close`; `xp` с value; `perf` с value 0/1/2 — closed/home/stats (12 секунд, первые 2 секунды прогрев); `quit`. `ready.json`, `ack.json`, `error.json` отделяют успешную загрузку и обработку команды от визуального результата. В perf driver принудительно выключает optional promotion/progress; это контроль измерения. `paint_body` измеряет прямой вызов настоящего метода рисования, дополнительно к XP events; поэтому режим perf — инструментированный stress fixture. `tickIntervalsMs` — интервал server OnTick, не GPU frame time.
