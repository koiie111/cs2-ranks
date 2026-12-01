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

## Последний native HUD

Измерен `Ranks_Hud.dll` SHA-256 `E45AF1BE2969635350C6241FA948053A84194F4E9613F533A2F6608D16E3680C`; Core `480085205B2CB9E845F30B9D079180927F342CD9968D0DDD83F98C20AC3A2F6D`, API `E69B5BC255DEA8F93A1100EAA0D966BC6DCEF952CAE78C700434BEF2A27717D5`. Payload ресурсов — latest `ranks-hud-v1-decay-gate`, установлен loose. Чистый cold start после deferred enumeration больше не дал Globals exception.

Один реальный controller,1920×1080, `engine_no_focus_sleep=0`, `fps_max=120`. Ввод XP — API,16 изменений каждые0.25 simulation seconds, без переходов уровня; естественная игровая статистика остановлена только в QA. Пять фаз по12 simulation seconds: первые2 прогрев, следующие10 измерение (640 XP samples и40 paint samples/фазу). Baseline временно отписывает и восстанавливает настоящий HUD observer.

| Фаза | Applied API p95/p99,мкс | Managed B/call | Добавлено к baseline |
|---|---:|---:|---:|
| Observer отключён |5.1/5.9|32|—|
| HUD закрыт,promotion выключен |6.1/7.0|32|**0 B**|
| HUD закрыт,promotion включён,уровень тот же |9.3/10.0|32|**0 B**|
| Home открыт |15.5/20.1|61.775|включает one-shot scheduling|
| Stats открыт |12.1/14.2|85.1375|включает one-shot scheduling|

32 B baseline остаются внутри настоящего native-backed API. Предыдущий DLL добавлял104 B в закрытом HUD; после выноса closures оставалось32 B из лишнего SteamID getter, после окончательной правки добавлено0 B в обоих закрытых режимах.

Прямой настоящий paint через compiled delegate: Home p95/p99 **20.9/23.4мкс**,1112 B/call; Stats **34.6/36.8мкс**,5200 B/call. Driver добавляет direct paint поверх обычного one-shot repaint: это инструментированный stress fixture. XP подаётся пакетами; это не48 разных живых клиентов.

Server OnTick wall intervals,p95/p99: Home **17.0735/17.3140мс**, Stats **17.1141/17.4766мс**. Baseline p99 30.4066мс,max31.4105мс; в начале серии был foreground activation от read-only capture, рабочий стол не изолировался от других приложений. Это интервалы server callbacks в listen client, **не GPU frame time и не доказательство renderer FPS**. Timer ограничивает обновления четырьмя на simulation second; при замедленной listen simulation wall cadence может быть ниже.

```powershell
pwsh -NoProfile -File tools/perf/ranks-native/hud-run.ps1 -QaRoot E:/tmp/ranks-hud-perf-20261201
python tools/perf/ranks-native/summarize_hud.py E:/tmp/ranks-hud-perf-20261201/final-native-hud-results
```

Сырые финальные samples,SHA и acceptance snapshots скопированы в `E:/tmp/ranks-hud-perf-20261201/final-native-hud-results`; последующая DM-проверка не должна их перезаписывать.

## SQL и безопасность действий

`CoreChecks --database` выполнен на отдельной MySQL8.0.43 / loopback43318 с уникальными временными таблицами. Прошли24 concurrent first joins, delayed/locked save,idempotent reset/reload, независимая авторизация во время блокировки,new/legacy/migrated Hits schemas. Проверка нашла и исправила legacy `ResetPlayerData`: колонку `rank` нужно экранировать на MySQL8. Suite исторически печатает MariaDB, фактический движок этого прогона — MySQL8.

Для SQL suite переменная `RANKS_CHECKS_MYSQL` переопределяет connection string выделенной тестовой базы; строка не печатается. Suite создаёт и удаляет только таблицы со случайным `checks_` prefix.

XP target исправлен отдельно: `#userid` использует UserId, старый общий `#slot` helper сохранён. Регрессия со slot2/userid17 против slot17/userid99, hostuserid0 и отсутствующим ID прошла.

Новая форма `ranks_commit` на реальном LAN выдержала5 секунд без ввода:350XP сохранились, fixture adjust1→1. Cancel также оставил350. Две явные последовательные инъекции server-side `MenuEvent(ranks_commit)` дали450XP и **ровно один** новый adjust1→2. Это проверяет реальный handler→HTTP fixture→API chain и одноразовый callback; server route не выдаётся за физический native click. Ранний вариант формы отклонён после неожиданного результата при обнаруженном параллельном вводе; приёмка относится к dedicated commit-кнопке. Founder отдельно снял форму read-only1280×960.

## Персональная notice без нового HTTP

На открытом Home ordinary-policy=true:29999→30000→30001→29999 дали отправленное session state `RanksDecay.show`:false→true→true→false. Между значениями600мс; context request counter8→8. Значение взято из cache реально отправленных native classes, дополняется чистым визуальным кадром1920×1080 при30000. Это не браузерная модель. Founder также подтвердил обновление notice и bar при переходе29999→30000 без открытия Home.

## VPK runtime

CRC/MD5 пакетов проверены независимо. Native VPK mount остаётся **неподтверждённым**: startup с custom VPK давал ранний minidump/stall до CSS; часть попыток совпала с другими CS2 процессами и занятым UDP27985. Позднее встречался ранний startup stall и на loose-контроле, поэтому причиной не объявляется формат пакета. UI/perf выше выполнены на loose payload, совпадающем с manifest. Чужие процессы не останавливались. Для собственных дальнейших запусков выбран27996 и `-multirun`.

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

Runner отказывается работать без marker, при занятом TCP/UDP LAN порте или уже работающем целевом executable. При timeout завершает только собственный сохранённый PID с проверкой пути. После проверки завершить собственную MySQL через `mysqladmin --no-defaults --host=127.0.0.1 --port=43318 --user=root shutdown`; проверить отсутствие listeners. Сырые JSON текущего прогона находятся в `E:/tmp/ranks-hud-perf-20261201/results`.

`tools/perf/ranks-native/HudQa` — отдельный persistent driver для native HUD/визуальных проверок; не устанавливать вместе с `RankQa`. Команды через `plugins/HudQa/command.json`, например `{"id":"1","action":"open"}` — настоящий `css_ranks`; `screen` с value 0/1 — home/stats; `visual` — синтетические постоянные bar/toast; `close`; `xp` с value; `perf` с value 0/1/2 — closed/home/stats (12 секунд, первые 2 секунды прогрев); `quit`. `ready.json`, `ack.json`, `error.json` отделяют успешную загрузку и обработку команды от визуального результата. В perf driver принудительно выключает optional promotion/progress; это контроль измерения. `paint_body` измеряет прямой вызов настоящего метода рисования, дополнительно к XP events; поэтому режим perf — инструментированный stress fixture. `tickIntervalsMs` — интервал server OnTick, не GPU frame time.
