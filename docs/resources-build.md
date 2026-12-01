# Ranks HUD: ресурсы и нативная проверка

## Сборка

Из PowerShell в корне репозитория:

```powershell
./tools/build-resources.ps1 -Validator 'C:/Users/koiie/.codex/skills/cs2-panorama-hud/scripts/validate.py' -Output artifacts/ranks_hud_review_dir.vpk
python tools/test_resources.py
```

Нужны Python 3 и установленные CS2 Workshop Tools. `-Cs2Root` задаёт путь установки, `-Addon ranks_hud_<имя>` — отдельный dev addon. `-Validator` необязателен: без него скрипт пропускает внешнюю Panorama-проверку. Уже существующий VPK не перезаписывается; выберите другой `-Output`.

Скрипт копирует исходники в отдельный content addon, запускает настоящий Valve resourcecompiler.exe и упаковывает только compiled URIs из `addon/manifest.json`. Обычные gameinfo, overrides, серверы и Workshop не меняются.

## Итоговый пакет и контракт

Пакет decay-gate: ignored `artifacts/ranks_hud_decay_gate_dir.vpk`, 464838 байт, SHA256 `C3D5DCBF5918208194570DD08AB1C16366309EA990826556104B1E41E713E4E8`. Revision: `ranks-hud-v1-decay-gate`.

Все 29 ресурсов скомпилированы; три XML и CSS с 33 свойствами прошли validate.py. Старые panel IDs сохранены. Добавлены `ranks_commit` с `{s:commitLabel}` для отдельного канала подтверждения и `RanksDecay` с начальным `Note Hide` для порога 30 000 XP. Manifest фиксирует состав и IDs.

В этой установке CS2 нет vpk.exe. Используется адаптированный существующий локальный packer: VPK v2 с embedded data и стандартной секцией other-MD5. Проверяется точный состав из 29 entries, фактические payload CRC, длина, три MD5 и совпадение со свежими compiled files. Три теста проверяют повреждения пакета и контракт IDs. Исходные PNG нужны для сборки; VPK, compiled files и screenshots игнорируются git.

## Нативный HUD

Loose compiled resources загружены в отдельную локальную копию CS2 с LAN listen server. Проверены реальные строки, иконки и клики, Hero ›, переносы, лидеры и отдельная кнопка подтверждения. При 1280×720 клик внутри пассивного bar сделал выстрел (ammo 13→12), внутри toast — второй (12→11): пассивные элементы не захватывают ввод.

На последнем matched decay-gate build в открытом home проверены XP 29 999→30 000→30 001→29 999: подсказка false→true→true→false. Счётчик HTTP context остался 8→8; состояние обновляется от персонального Core event на game thread. При скрытии строка не оставляет пустого места. Имя ранга на боевой панели отправляется актуальной HUD DLL.

Чистые screenshots лежат в ignored `artifacts/screenshots/`:

- `final-home-30000-1920x1080.png` — последняя подсказка при 30 000, настоящее звание и Hero ›.
- `final-gate-29999-before-1920x1080.png` — 29 999 без подсказки и пустой строки; имя ранга на bar.
- `final-confirm-1280x960.png` — отдельное подтверждение 350 + 100 = 450 XP; без оконных кликов.
- `final-leaders-1024x768.png` — нативный список, иконки и своя позиция.
- `passthrough-bar-1280x720.png` / `passthrough-toast-1280x720.png` — проход ввода в игру.

Все оконные проверки координируются с владельцем изолированного клиента. После проверки выполняется CUA reset и завершаются только созданные для неё helper-процессы; чужие процессы не меняются.

## Ограничение доставки VPK

Структурная проверка VPK проходит, но его нативное монтирование в изолированном retail client пока не принято: ранние падения и зависания не удалось надёжно отделить от конфликтов запусков и особенностей search paths. Успешная загрузка loose files не доказывает доставку VPK. Ни публикация в Workshop, ни production deployment не выполнялись. Dev search path — стенд проверки, а не утверждённый способ доставки игрокам.

## DM13

Обычный Core и special DM Core — разные условия. В [dm13-hud-compatibility.md](dm13-hud-compatibility.md) описаны компактные patches, curator guard и ownership уведомлений. `./tools/check-dm13-patches.ps1` проверяет patches на свежих копиях существующего special source без изменения checkout. Оба apply checks и сборки прошли. Нативный DM smoke выполнен отдельно на том же изолированном экземпляре в dedicated-режиме: синтетический controller подтвердил capabilities и подавление второго server-side handle, а выключенная персональная настройка закрыла оба handle. Настоящий Steam join, визуальное повышение, четыре игрока и fallback после выгрузки не приняты. Детали и очищенный JSON — в документе совместимости. Собственный dedicated остановлен, ordinary-файлы восстановлены.
