"""Exercise the standalone HUD fixture with Playwright and installed Chrome."""

import argparse
import re
from pathlib import Path
from playwright.sync_api import sync_playwright, expect


def check(p):
    def click(label, exact=True):
        p.get_by_role("button", name=label, exact=exact).click()

    def has(text):
        expect(p.locator("#content")).to_contain_text(text)

    def role(name):
        p.select_option("#role", name)

    def scenario(name):
        p.select_option("#scenario", name)

    def back():
        p.locator("#back").click()

    def open_menu():
        p.locator("#open").click()

    def section(name):
        open_menu()
        click("Управление")
        click("Управление сезонами", False)
        if p.locator("#content").get_by_text("Привязать игровой сеанс").count():
            click("Перейти к привязке")
            click("Привязать сеанс")
        click(name, False)

    def use_season(name):
        section("Сезоны")
        click(name, False)

    def confirm(phrase):
        p.locator("#reason").fill("Проверка макета")
        p.locator("#phrase").fill(phrase)
        click("Подтвердить")

    def target():
        open_menu()
        click("Управление")
        click("Опыт игроков", False)
        p.locator("#onlineSearch").fill("sova")
        click("sova", False)

    def enter_amount(label, amount):
        click(label)
        p.locator("#amount").fill(str(amount))
        click("Продолжить")

    for width, height, square in [
        (1280, 720, False),
        (1280, 960, True),
        (1920, 1080, False),
    ]:
        p.set_viewport_size({"width": width, "height": height})
        p.locator("#square" if square else "#wide").click()
        frame = p.locator(".frame").bounding_box()
        assert (
            abs(frame["width"] / frame["height"] - (4 / 3 if square else 16 / 9)) < 0.01
        )
        for key in ["Моя статистика", "Лидеры", "Настройки", "Сезон №7 · Начисления XP"]:
            click(key)
            assert p.locator(".content").evaluate("(e)=>e.scrollWidth<=e.clientWidth+1")
            back()
    expect(p.get_by_role("button", name="Управление", exact=True)).to_have_count(0)
    click("Моя статистика")
    click("Попадания и урон", False)
    has("Урон броне")
    open_menu()
    click("Настройки")
    p.get_by_role("switch", name="Показывать прогресс в бою").click()
    click("В игру")
    expect(p.locator("#combat .points")).to_have_text("1 480 / 1 500 XP")
    expect(p.locator("#combat .remaining")).to_have_text("До повышения — ещё 20 XP")
    p.reload()
    click("Настройки")
    expect(p.get_by_role("switch", name="Показывать прогресс в бою")).to_be_checked()
    p.get_by_role("switch", name="Показывать прогресс в бою").click()
    p.locator("#simulate").click()
    expect(p.locator("#promotion")).to_be_visible()
    expect(p.locator("#combat")).to_be_hidden()
    open_menu()
    click("Настройки")
    p.get_by_role("switch", name="Показывать повышение").click()
    p.locator("#simulate").click()
    expect(p.locator("#promotion")).to_be_hidden()
    open_menu()
    click("Настройки")
    p.get_by_role("switch", name="Показывать повышение").click()
    click("Полный сброс статистики")
    click("Отмена")
    has("Настройки")
    click("Полный сброс статистики")
    click("Сбросить")
    has("Серебро I")

    click("Моя статистика")
    for label in ["Опыт", "Убийства", "Смерти", "Помощь", "Выстрелы", "Попадания"]:
        assert (
            p.locator(".metric")
            .filter(has=p.get_by_text(label, exact=True))
            .locator("b")
            .inner_text()
            == "0"
        )
    click("Попадания и урон", False)
    assert set(p.locator(".metric b").all_text_contents()) == {"0"}
    open_menu()
    scenario("monthly")
    notice = p.locator(".monthly-decay")
    expect(notice).to_have_text(re.compile(r"1-го числа каждого месяца.+30\s000 опыта и больше.+10% опыта"))
    for points in (29999, 30000, 30001, 29999):
        p.evaluate("(points) => { self.xp = points; render(); }", points)
        expect(notice).to_have_count(int(points >= 30000))
    scenario("locked")
    p.evaluate("() => { self.xp = 40000; render(); }")
    expect(notice).to_have_count(0)
    scenario("premier")
    expect(p.locator(".monthly-decay")).to_have_count(0)
    expect(p.locator(".hero .premier")).to_have_attribute(
        "aria-label", re.compile("14.*880")
    )
    click("Настройки")
    p.get_by_role("switch", name="Показывать прогресс в бою").click()
    for square in [True, False]:
        p.locator("#square" if square else "#wide").click()
        click("В игру")
        expect(p.locator("#combat .premier img")).to_be_visible()
        expect(p.locator("#combat .points")).to_have_text("14 880 / 15 000")
        expect(p.locator("#combat .remaining")).to_have_text("До повышения — ещё 120")
        panel = p.locator("#combat").bounding_box()
        assert (
            panel["y"] + panel["height"] < p.locator("#weaponSlots").bounding_box()["y"]
        )
        open_menu()
    p.locator("#simulate").click()
    expect(p.locator("#promotion .premier")).to_have_attribute(
        "aria-label", re.compile("15.*000")
    )
    open_menu()
    click("Лидеры")
    expect(p.locator(".pod .premier img")).to_have_count(3)
    p.locator("#mode").select_option("dm")
    expect(p.locator(".pod .classic img")).to_have_count(3)
    assert p.locator("button.boardrow .classic img").count() > 0
    p.locator("#mode").select_option("bhop")
    expect(p.locator(".boardrow .rank-art")).to_have_count(0)
    open_menu()
    click("Настройки")
    p.get_by_role("switch", name="Показывать прогресс в бою").click()
    scenario("max")
    expect(p.locator(".hero .points")).to_have_text("10 000 XP")
    expect(p.locator(".hero .remaining")).to_have_text("Высшее звание")
    has("Высшее звание")
    scenario("new")
    has("Серебро I")
    scenario("offline")
    click("Лидеры")
    has("временно недоступен")
    scenario("empty")
    click("Лидеры")
    has("пока нет")
    scenario("locked")
    expect(p.locator(".monthly-decay")).to_have_count(0)
    click("Лидеры")
    has("снимок")
    scenario("dm")
    expect(p.locator(".monthly-decay")).to_have_count(0)
    click("Лидеры")
    expect(p.locator("#mode")).to_have_value("dm")
    scenario("normal")
    expect(p.locator(".monthly-decay")).to_have_count(0)
    click("Лидеры")
    expect(p.locator(".boardrow.own")).to_have_count(1)
    click("Следующая страница")
    expect(p.locator(".boardrow.own")).to_have_count(1)
    p.locator("#period").select_option("archive")
    has("Архив")
    p.locator("#mode").select_option("mirage")
    click("Купить опыт на сайте")
    click("Ссылка в личный чат")
    has("https://4ill.ru/ranks/1")
    open_menu()
    click("Лидеры")
    p.locator("#mode").select_option("bhop")
    click("Следующая страница")
    p.locator("#map").select_option("Skyline")
    p.locator("#rev").select_option("1")
    p.locator("#style").select_option("Sideways")
    p.locator("#period").select_option("week")
    p.locator("#search").fill("нет такого")
    has("Игрок не найден")
    p.locator("#search").fill("")
    p.locator("#period").select_option("all")
    p.locator("#search").fill("76561198000000100")
    p.locator("button.boardrow").first.click()
    has("Дата рекорда")
    back()
    click("Мой прогресс")
    has("Лучшее время")
    role("moderator")
    click("Лидеры")
    p.locator("#mode").select_option("bhop")
    click("Модерация на сайте")
    has("/admin/bhop")

    for limited_role in ["player", "root", "senior"]:
        role(limited_role)
        expect(p.get_by_role("button", name="Управление", exact=True)).to_have_count(0)
    for allowed_role in ["curator", "deputy", "founder"]:
        role(allowed_role)
        target()
        enter_amount("Выдать опыт", 25)
        has("Подтвердить выдачу")
        # Simulate a revoked permission while the confirmation remains open.
        p.locator("#role").evaluate("(el) => { el.value = 'root'; }")
        click("Подтвердить")
        expect(p.get_by_role("button", name="Управление", exact=True)).to_have_count(0)
    role("curator")
    target()
    has("3 200")
    click("Выдать опыт")
    click("Личный ввод: Количество опыта")
    p.locator("#promptText").fill("555")
    p.keyboard.press("Escape")
    expect(p.locator("#amount")).to_have_value("100")
    click("Личный ввод: Количество опыта")
    p.locator("#promptText").fill("250")
    click("Готово")
    click("Продолжить")
    has("3 450")
    click("Отмена")
    back()
    has("3 200")
    enter_amount("Выдать опыт", 250)
    click("Подтвердить")
    has("3 450")
    enter_amount("Снять опыт", 250)
    click("Подтвердить")
    has("3 200")
    scenario("locked")
    expect(p.locator(".monthly-decay")).to_have_count(0)
    target()
    has("Изменение опыта закрыто")
    scenario("normal")
    expect(p.locator(".monthly-decay")).to_have_count(0)
    role("founder")
    click("Управление")
    expect(p.get_by_role("button", name=re.compile("Опыт игроков"))).to_have_count(1)
    section("Обзор")
    has("Europe/Saratov")
    section("Награды")
    has("Каталог закрыт")
    use_season("№6")
    click("Выгрузить CSV")
    has("/seasons/admin/export/6")
    back()
    click("Награда №12", False)
    click("Отозвать")
    confirm("ОТОЗВАТЬ НАГРАДУ 12")
    has("Отозвана")
    click("Перевыдать")
    confirm("ПЕРЕВЫДАТЬ НАГРАДУ 12")
    has("Выдана")
    use_season("№7")
    click("Предпросмотр рейтинга")
    has("раундов")
    use_season("№8")
    click("Редактировать")
    p.locator("#name").fill("Декабрь 2026")
    click("Сохранить")
    has("Декабрь 2026")
    click("Запланировать")
    confirm("НЕВЕРНО")
    has("Точная фраза")
    confirm("ЗАПЛАНИРОВАТЬ СЕЗОН 8")
    has("Запланирован")
    click("Запросить активацию")
    confirm("АКТИВИРОВАТЬ СЕЗОН 8")
    has("В очереди")
    use_season("№7")
    click("Клонировать")
    click("Сохранить")
    section("Сезоны")
    click("№9", False)
    click("Отменить сезон")
    confirm("ОТМЕНИТЬ СЕЗОН 9")
    has("Отменён")
    section("Служебные задачи")
    click("Пробный расчёт")
    has("В очереди")
    section("Служебные задачи")
    click("Проверка итогов", False)
    click("Повторить задачу")
    confirm("ПОВТОРИТЬ JOB 00000000-0000-4000-8000-000000000001")
    has("В очереди")
    section("Служебные задачи")
    click("Завершить сезон")
    confirm("ЗАВЕРШИТЬ СЕЗОН 7")
    has("Завершение сезона")
    click("Включить сезонный движок")
    confirm("ВКЛЮЧИТЬ СЕЗОННЫЙ ДВИЖОК")
    has("Переключение движка")
    click("Повторная доставка события", False)
    has("недоступен")
    section("Корректировки")
    has("Очередь корректировок не развёрнута")
    section("Аудит")
    p.locator("#action").fill("Отозвать")
    click("Применить фильтры")
    click("Отозвать", False)
    has("Проверка макета")
    section("Режимы")
    click("Настройки режима", False)
    p.locator("#weeks").fill("5")
    click("Сохранить")
    click("Настройки режима", False)
    expect(p.locator("#weeks")).to_have_value("5")
    section("Режимы")
    click("Подключить режим", False)
    p.locator("#label").fill("Тестовый")
    p.locator("#alias").fill("test")
    p.locator("#sid").fill("99")
    click("Сохранить")
    has("Тестовый")
    section("Сезоны")
    click("Создать черновик")
    p.locator("#name").fill("Старт")
    click("Сохранить")
    has("Старт")
    section("Награды")
    click("Создать награду")
    p.locator("#name").fill("Участник")
    p.locator("#code").fill("test")
    p.locator("#desc").fill("Тестовая награда")
    click("Сохранить")
    click("Участник", False)
    click("Редактировать")
    p.locator("#enabled").select_option("1")
    p.locator("#reason").fill("Проверка")
    click("Сохранить")
    expect(p.locator("#notice")).to_contain_text("изображение")
    back()
    click("Заменить изображение")
    import base64

    p.locator("#assetFile").set_input_files(
        {
            "name": "test.png",
            "mimeType": "image/png",
            "buffer": base64.b64decode(
                "iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAIAAABLbSncAAAAFElEQVR4nGNUTNZhwAaYsIoOWgkAjx0AwLWBV4MAAAAASUVORK5CYII="
            ),
        }
    )
    p.locator("#assetReason").fill("Обновить значок")
    click("Сохранить изображение в макете")
    has("Версия")
    click("Редактировать")
    p.locator("#enabled").select_option("1")
    p.locator("#reason").fill("Готово")
    click("Сохранить")
    has("Активна")
    section("Обзор")
    back()
    click("Завершить привязку")
    has("Моё звание")
    role("player")
    p.keyboard.press("Escape")
    expect(p.locator("#overlay")).to_be_hidden()


def check_awards(p):
    p.get_by_role("button", name="Сезон №7 · Начисления XP").click()
    expect(p.locator("#content")).to_contain_text("14.12.2026 00:00")
    expect(p.get_by_role("heading", name="Начисления")).to_be_visible()
    expect(p.get_by_role("heading", name="Списания")).to_be_visible()
    expect(p.locator(".guide-rate").filter(has_text="Убийство")).to_have_text("Убийство+13 XP")
    expect(p.locator(".guide-rate").filter(has_text="Смерть")).to_have_text("Смерть−20 XP")
    p.select_option("#scenario", "monthly")
    p.get_by_role("button", name="Как начисляется опыт").click()
    expect(p.locator(".guide-season")).to_have_count(0)
    expect(p.locator(".guide-rates")).to_have_count(2)
    p.locator("#back").click()
    for chat, popup in [(False, False), (True, False), (False, True), (True, True)]:
        p.get_by_role("button", name="Настройки", exact=True).click()
        for name, enabled in [("Начисления XP в чате", chat), ("Начисления XP внизу экрана", popup)]:
            control = p.get_by_role("switch", name=name)
            if (control.get_attribute("aria-checked") == "true") != enabled:
                control.click()
        p.locator("#sampleXp").click()
        assert p.locator("#awardChat").is_visible() == chat
        assert p.locator("#awardPreview").is_visible() == popup
        p.locator("#open").click()
    p.reload()
    p.get_by_role("button", name="Настройки", exact=True).click()
    expect(p.get_by_role("switch", name="Начисления XP внизу экрана")).to_have_attribute("aria-checked", "true")


if __name__ == "__main__":
    args = argparse.ArgumentParser()
    args.add_argument(
        "html", type=Path, default=Path(__file__).with_name("ranks-hud.html"), nargs="?"
    )
    args.add_argument(
        "--chrome", help="Path to Chrome; defaults to Playwright Chromium"
    )
    opt = args.parse_args()
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=opt.chrome)
        page = browser.new_page(locale="ru-RU")
        page.set_default_timeout(3500)
        errors = []
        requests = []
        page.on("pageerror", lambda error: errors.append(str(error)))
        page.on(
            "request",
            lambda r: (
                requests.append(r.url)
                if r.url.startswith(("http:", "https:"))
                else None
            ),
        )
        page.goto(opt.html.resolve().as_uri())
        check(page)
        award_page = browser.new_page(locale="ru-RU")
        award_page.goto(opt.html.resolve().as_uri())
        check_awards(award_page)
        award_page.close()
        assert not errors, errors
        assert not requests, requests
        browser.close()
        print("OK · HUD scenarios, role boundaries, 3 viewports, offline browser run")
