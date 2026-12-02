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

Один реальный controller, 1920×1080, `engine_no_focus_sleep=0`, `fps_max=120`. Ввод XP — API, 16 изменений каждые 0.25 simulation seconds, без переходов уровня; естественная игровая статистика остановлена только в QA. Пять фаз по 12 simulation seconds: первые 2 прогрев, следующие 10 измерение (640 XP samples и 40 paint samples/фазу). Baseline временно отписывает и восстанавливает настоящий HUD observer.

| Фаза | Applied API p95/p99, мкс | Managed B/call | Добавлено к baseline |
|---|---:|---:|---:|
| Observer отключён |5.1/5.9|32|—|
| HUD закрыт,promotion выключен |6.1/7.0|32|**0 B**|
| HUD закрыт,promotion включён,уровень тот же |9.3/10.0|32|**0 B**|
| Home открыт |15.5/20.1|61.775|включает one-shot scheduling|
| Stats открыт |12.1/14.2|85.1375|включает one-shot scheduling|

32 B baseline остаются внутри настоящего native-backed API. Финальный observer добавляет 0 B в обоих закрытых режимах.

Home repaint через compiled delegate: p95/p99 **20.9/23.4 мкс**, 1112 B/call. Числа Stats **34.6/36.8 мкс**, 5200 B/call относятся к **открытию экрана Stats**, включая dispatch standing-запроса, без ожидания HTTP. В измеренном driver ошибочно вызывался wrapper `Stats`, тогда как штатный repaint выполняет `DrawStats`; это породило лишние standing-запросы в stress-фазе. Поэтому эти числа не считаются стоимостью repaint Stats. Runner исправлен на `DrawStats`; новых native repaint-цифр пока нет. XP подаётся пакетами, direct rendering добавлен поверх обычного one-shot repaint; 48 разных живых клиентов не запускались.

Server OnTick wall intervals,p95/p99: Home **17.0735/17.3140мс**, Stats **17.1141/17.4766мс**. Baseline p99 30.4066мс,max31.4105мс; в начале серии был foreground activation от read-only capture, рабочий стол не изолировался от других приложений. Это интервалы server callbacks в listen client, **не GPU frame time и не доказательство renderer FPS**. Timer ограничивает обновления четырьмя на simulation second; при замедленной listen simulation wall cadence может быть ниже.

```powershell
pwsh -NoProfile -File tools/perf/ranks-native/hud-run.ps1 -QaRoot E:/tmp/ranks-hud-perf-20261201
python tools/perf/ranks-native/summarize_hud.py E:/tmp/ranks-hud-perf-20261201/final-native-hud-results
```

Сырые финальные samples,SHA и acceptance snapshots скопированы в `E:/tmp/ranks-hud-perf-20261201/final-native-hud-results`; последующая DM-проверка не должна их перезаписывать.

Последующая Release-сборка дала Core SHA `197C8B18DF731432BC7B77D01FFFF824A58CD091B7A2093DE1EBE29813547EB6` и HUD SHA `94E2E214B729FC2967A4E2C0EFA29EBC4C51D80DE0BE123E80A4E1B23D4F63E7`. Сравнение IL из PE с измеренным backup подтвердило побайтовое совпадение Core ApplyStats/UpdateUserStatsLocal/NotifyPoints/API Set-Give-Take и HUD PointsChanged/ScheduleProgress/QueueProgress/Promote/RankIndex/PaintProgress/Stats/DrawStats/OnAllPluginsLoaded. Поэтому измерения относятся к тем же горячим путям текущего Release. Вся solution собрана с 0 ошибками и 3 ранее существовавшими предупреждениями.

## SQL и безопасность действий

`CoreChecks --database` выполнен на отдельной MySQL 8.0.43 / loopback 43318 с уникальными временными таблицами. Прошли 24 concurrent first joins, delayed/locked save, idempotent reset/reload, независимая авторизация во время блокировки, new/legacy/migrated Hits schemas. Проверка нашла и исправила legacy `ResetPlayerData`: колонку `rank` нужно экранировать на MySQL 8. Suite исторически печатает MariaDB, фактический движок этого прогона — MySQL 8.

Для SQL suite переменная `RANKS_CHECKS_MYSQL` переопределяет connection string выделенной тестовой базы; строка не печатается. Suite создаёт и удаляет только таблицы со случайным `checks_` prefix.

XP target исправлен отдельно: `#userid` использует UserId, старый общий `#slot` helper сохранён. Регрессия со slot 2 / userid 17 против slot 17 / userid 99, host userid 0 и отсутствующим ID прошла.

Новая форма `ranks_commit` на реальном LAN выдержала 5 секунд без ввода: 350 XP сохранились, fixture adjust 1→1. Cancel также оставил 350. Две явные последовательные инъекции server-side `MenuEvent(ranks_commit)` дали 450 XP и **ровно один** новый adjust 1→2. Это проверяет реальный handler→HTTP fixture→API chain и одноразовый callback; server route не выдаётся за физический native click. Ранний вариант формы отклонён после неожиданного результата при обнаруженном параллельном вводе; приёмка относится к dedicated commit-кнопке. Founder отдельно снял форму read-only 1280×960.

## Персональная notice без нового HTTP

На открытом Home ordinary-policy=true: 29999→30000→30001→29999 дали отправленное session state `RanksDecay.show`:false→true→true→false. Между значениями 600мс; context request counter 8→8. Значение взято из cache реально отправленных native classes, дополняется чистым визуальным кадром 1920×1080 при 30000. Это не браузерная модель. Founder также подтвердил обновление notice и bar при переходе29999→30000 без открытия Home.

## VPK runtime

CRC/MD5 пакетов проверены независимо. Native VPK mount остаётся **неподтверждённым**: startup с custom VPK давал ранний minidump/stall до CSS; часть попыток совпала с другими CS2 процессами и занятым UDP 27985. Позднее встречался ранний startup stall и на loose-контроле, поэтому причиной не объявляется формат пакета. UI/perf выше выполнены на loose payload, совпадающем с manifest. Чужие процессы не останавливались. Для собственных дальнейших запусков выбран 27996 и `-multirun`.

## Fan-out: отдельная модель

`python tools/perf/ranks-native/fanout_model.py` — детерминированная фикстура расписания, без CS2 и HTTP: 0/1/24/48 viewers, 64 XP events/simulation second/viewer, один ожидающий таймер 250 мс/viewer. Верхняя граница steady repaint — 0/4/96/192 на simulation second. Синхронное открытие или одновременное завершение задержанных открытий может дать burst 48 paints в одном tick. Это количество операций, не измеренная latency; 24/48 human clients не запускались.

## Воспроизведение и cleanup

Driver `tools/perf/ranks-native/RankQa.csproj` предназначен исключительно для disposable LAN-копии: он переводит локального controller в команду, завершает warmup, вызывает настоящие обработчики, пишет JSON и завершает свой listen server. Нужны независимые `gameinfo.gi`, cfg, addons, plugins/shared/configs/logs, свободный TCP/UDP порт, marker `ranks-perf-qa.marker` и выделенная loopback БД. Read-only бинарные файлы/VPK можно hard-link. Конфиг Core: MinPlayers=1, ShowExperienceMessages=false, InitialExperiencePoints=500, отдельная TableName/Connection; thresholds None=0,QA=500,QA2=1000.

1. Собрать baseline/current Release и driver. В отдельную копию установить зависимости/lang Core, общий `shared/RanksApi/RanksApi.dll` кандидата и `plugins/RankQa/RankQa.dll`.
2. Выполнить A/B runner и сводку:

```powershell
pwsh -NoProfile -File tools/perf/ranks-native/run.ps1 -QaRoot E:/tmp/ranks-hud-perf-20261201 -BaselineOutput E:/codex-worktrees/cs2-ranks-followup/Ranks/Ranks/bin/Release/net8.0 -CurrentOutput E:/codex-worktrees/cs2-ranks-hud-preview/Ranks/Ranks/bin/Release/net8.0
python tools/perf/ranks-native/summarize.py E:/tmp/ranks-hud-perf-20261201/results
```

3. Для HUD вместо RankQa установить persistent `HudQa` из одноимённого подпроекта. Команды — `plugins/HudQa/command.json`, например `{"id":"unique","action":"open"}`. Поддержаны open,screen,close,xp,setxp,visual,diagnose,pause,baseline,promotionperf,perf,adminconfirm,routecancel,routecommit,quit. Visual — синтетические постоянные bar/toast с включённым progress preference. Route-команды инжектируют server-side PanelEvent. Ready/ack/error JSON отделяют обработку команды от визуального результата. Resolution/hideconsole через client commands на этой сборке ограничены FCVAR, acknowledged dispatch не считается изменением окна.

Для SQL suite `RANKS_CHECKS_MYSQL` переопределяет connection string отдельной тестовой базы; строка не печатается. Suite создаёт/удаляет только случайные `checks_` таблицы:

```powershell
dotnet run --project Ranks/Ranks/tests/CoreChecks.csproj -c Release -- --database
```

Собственные ordinary CS2 и MySQL остановлены; UDP 27996 / TCP 43318 освобождены, тестовая ranks_qa удалена. Чужие процессы не трогались. Архив ordinary DLL/config/gameinfo/source передан для отдельной DM-проверки: `E:/tmp/ranks-hud-perf-20261201/ordinary-backup`. Reusable launcher — `launch-qa.ps1` в том же QA root. Parent-owned HTTP fixture 43319 завершается его владельцем. Поздний clean1280 startup заблокирован одновременно работающим чужим GUI; повторять запуск бесконечно не стали. Уже имеются read-only confirm1280×960 и чистые 1920 кадры с notice/без notice.
