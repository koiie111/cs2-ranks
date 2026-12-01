# Сборка ресурсов Ranks HUD

Запуск из PowerShell: `./tools/build-resources.ps1`. Нужны Python 3 и CS2 Workshop Tools. Каталог CS2 задаётся через `-Cs2Root`. При наличии дополнительного валидатора укажите путь к его скрипту через `-Validator`. Используется отдельный addon `ranks_hud_review_20261201`; другой задаётся через `-Addon ranks_hud_<имя>`. Существующие VPK не перезаписываются: задайте новый `-Output`.

## Компиляция и контракт

Все 29 ресурсов собраны настоящим Valve resourcecompiler.exe. validate.py проверяет три XML и CSS с 33 свойствами. `addon/manifest.json` перечисляет исходники, compiled URIs и panel IDs. Старые IDs сохранены; намеренно добавлен `ranks_commit` перед пулом строк с `{s:commitLabel}` для отдельного канала подтверждения.

`python tools/test_resources.py` — три проверки прошли: испорченные payload и MD5 отклоняются, IDs совпадают с manifest.

В финальных ресурсах: Hero › справа с отступом 16 виртуальных пикселей; Muted/Note — 17; прогресс содержит rankName размером 16, points, полоску и полностью переносимый remaining в колонке шириной 210. Background-size — 100% 100%; notice имеет явную ширину для переноса.

## VPK

`tools/pack_vpk.py` адаптирован из существующего локального Drops packer. В этой установке CS2 нет vpk.exe. Создаётся VPK v2 с embedded data и стандартной секцией other-MD5 размером 48 байт. `tools/check_vpk.py` проверяет точный набор из 29 entries, длину, фактический CRC payload, три MD5 и соответствие свежим compiled files.

Текущий пакет: ignored `artifacts/ranks_hud_commit_dir.vpk`, 464809 байт, SHA256 `AE2D1FFF0AE9EFC05B8809A951AEC310612E7207D41E8AAE32836C74EDAF2ED8`; revision `ranks-hud-v1-commit`. Лог вне git: `E:/tmp/ranks-hud-resource-build-commit.log`. Исходные PNG — необходимые assets; compiled files, VPK и screenshots игнорируются git.

**Нативное монтирование VPK пока не принято.** В изолированной копии были ранние падения и зависания при VPK mount; часть прогонов также конфликтовала с чужими процессами и портами. Проверенные структура, CRC и MD5 не доказывают engine acceptance. Loose compiled resources загружаются и отображаются. Пакеты не публиковались в Workshop и не устанавливались на прод.

## Нативные проверки

Изолированный listen client предоставлен агентом core; gameinfo обычной установки не менялся. Чистые screenshots находятся в ignored `artifacts/screenshots/`:

- 1280×720: home и stats, реальные клики; dialog variable transport работает. Клик внутри пассивного bar уменьшил ammo с 13 до 12, внутри toast — с 12 до 11. Пассивные элементы не захватывают ввод.
- 1024×768 на final2 resources: `final-home-silver-1024x768.png` показывает Серебро IV, 350/400, remaining 50, обязательную строку про 1-е число и 30 000, Hero ›. `final-leaders-1024x768.png` — native клик, список, иконки и своя позиция.

При 1280×720 прежняя пассивная панель была x=1047, y=410, w=187, h=44; toast — x=569, y=86, w=142, h=40. Пистолет ниже и левее bar. После увеличения шрифта и колонки панель растёт вверх; остаток на 4:3 переносится и остаётся видимым. Верхняя строка rankName требует актуальную HUD DLL: старый runtime DLL её не отправлял.

Следующий прогон должен использовать matched HUD DLL и commit resources: нужны финальные 1280×960 и 1920×1080, имя ранга на bar, подтверждение и отмена без исполнения. Предыдущий admin result screenshot неоднозначен из-за обнаруженного внешнего ввода; его нельзя считать доказательством guard.

После каждой проверки выполнялся CUA reset, новые helper-процессы завершались; чужой старый helper не останавливался. Оконный ввод между агентами координируется.

## DM13

Отдельная совместимость описана в [dm13-hud-compatibility.md](dm13-hud-compatibility.md). В PR включены только компактные patches поверх special Core и Deathmatch. `./tools/check-dm13-patches.ps1` проверяет их на свежих копиях исходников без изменения checkout. Оба apply checks и сборки прошли; нативная DM интеграция отдельно не принята.
