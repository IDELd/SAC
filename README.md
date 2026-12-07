# SAC — Super Anti Cheat

Серверный алгоритмический античит для **Counter-Strike 2**, работающий поверх
[Metamod:Source](https://www.sourcemm.net/) и [CounterStrikeSharp](https://docs.cssharp.dev/).

> **SAC 1.0** — текущая, полностью алгоритмическая версия, без использования ИИ/LLM.
> Дальнейшее развитие проекта: **SACnet** (закрытая сеть доверенных игроков) и **SAC 2.0** (SAC 1.0 + ИИ) ведутся отдельно.
> Плагин работает автономно на CS2-сервере — внешние интеграции (например, Telegram-бот) не используются.

## Возможности

- **17 алгоритмических модулей детекции**: Aimbot, Aimlock, SilentAim, InhumanAccuracy,
  IrregularBehavior, AutoStrafe, Bhop, Hyperscroll, Nulls, AntiAim, DllInjection,
  DeSubticking, DoubleTap, InvalidCvar, InvalidInput, NameChanger, SubtickSpam.
- **Система жалоб** через внутриигровую команду `!sac_report` (игровое меню выбора цели и причины).
- **Массовая проверка сервера**: при 3 уникальных жалобах на одного игрока за 10 минут
  все модули временно ужесточают чувствительность в 2 раза на 3 минуты.
- **Система из 4 прогрессивных предупреждений**: попытки 1–2 — простое убийство (slay),
  попытка 3 — обнуление игрового баланса + slay, попытка 4 — бан на 168 часов и кик.
  Счётчик сохраняется между сессиями (`warnings.json`) и сбрасывается после 10 "чистых" раундов.
- **Показательное устранение читера ботом «SAC»** (`SacKillService`) — доступно как отдельная
  демонстративная механика для активных, ещё не забаненных читеров.
- **Поведение забаненных игроков**: могут зайти на сервер и выбрать команду, но автоматически
  убиваются в начале каждого раунда, пока действует временный бан (`bans.json`).
- **Режим "шизофрении"**: психологическое давление на читера перед финальным баном
  (фейковые сообщения, фейковые уведомления SAC, фейковый VAC-экран, ослепление,
  сброс оружия, заморозка, фейковые игроки, "невидимые ловушки").
- **Окно согласия на сбор данных** при подключении — отказ ведёт к кику с обратным отсчётом.
- **Подсказка о команде жалобы** в начале каждого раунда.
- **Автобан и отмена матча** в Competitive/Premier/Wingman при финальном (4-м) предупреждении.
- **SACnet**: реестр доверенных игроков с пожизненным баном за измену сети.
- **Запись демок матча** через SourceTV (`tv_record`/`tv_stoprecord`), привязанных к метаданным матча.
- **Сбор анонимизированного датасета** игровых событий (SteamID хешируется SHA-256,
  ники заменяются), включая отдельные персональные логи по каждому игроку.

## Требования

- CS2 Dedicated Server
- [Metamod:Source](https://www.sourcemm.net/downloads/) (последняя версия под CS2)
- [CounterStrikeSharp](https://github.com/roflmuffin/CounterStrikeSharp) v1.0.305+
- .NET SDK 8.0 (для сборки)

## Установка

1. Соберите проект (см. раздел «Сборка») или скачайте готовую сборку.
2. Скопируйте содержимое `bin/Release/net8.0/` (включая `SAC.dll` и папку `Config/`)
   в `game/csgo/addons/counterstrikesharp/plugins/SAC/`.
3. Отредактируйте `Config/sac_config.json` — обязательно смените `salt` на случайную
   строку из 32 символов.
4. Перезапустите сервер или выполните `css_plugins reload SAC`.

## Сборка

```bash
git clone https://github.com/<your-org>/SAC-AntiCheat.git
cd SAC-AntiCheat
dotnet restore
dotnet build -c Release
```

Готовая сборка появится в `SAC/bin/Release/net8.0/SAC.dll`.

## Конфигурация

Файл `Config/sac_config.json`:

| Параметр                          | Описание                                                        |
|-------------------------------------|-------------------------------------------------------------------|
| `salt`                              | Соль для хеширования SteamID в датасете                          |
| `http_port`                         | Зарезервированный порт (не используется без внешних интеграций)  |
| `reports_for_masscheck`             | Число уникальных жалоб для запуска массовой проверки             |
| `report_window_seconds`             | Окно накопления жалоб, секунд                                    |
| `aimbot_max_angular_velocity`       | Порог угловой скорости прицела, °/с                              |
| `aimbot_preshot_window`             | Окно анализа "рывок-выстрел", секунд                             |
| `bhop_timing_tolerance`             | Минимальный тайминг прыжка после приземления, секунд             |
| `inhuman_accuracy_threshold`        | Порог доли хедшотов                                               |
| `competitive_game_modes`            | Список game_mode, считающихся соревновательными                  |
| `warning_attempts_before_ban`       | Количество предупреждений перед окончательным баном (по умолчанию 4) |
| `warning_reset_after_clean_rounds`  | Число "чистых" раундов для сброса счётчика предупреждений        |
| `ban_duration_hours`                | Длительность временного бана после исчерпания попыток, часов     |
| `demo_recording_enabled`            | Включить запись демок матчей через SourceTV                      |
| `demo_folder`                       | Папка для сохранения демок (относительно каталога плагина)       |
| `consent_required`                  | Показывать окно согласия на сбор данных при подключении          |
| `consent_kick_delay_seconds`        | Задержка кика при отказе от согласия, секунд                     |
| `tip_message_enabled`               | Показывать подсказку о команде `!sac_report` в начале раунда     |

## Команды

| Команда        | Описание                              |
|-----------------|----------------------------------------|
| `!sac_report`   | Открыть меню жалобы на игрока          |
| `!sac_status`   | Показать статус SAC и ID текущего матча|
| `!sac_appeal`   | Открыть меню апелляции                 |

## Система прогрессивных предупреждений

При срабатывании любого модуля детекции игроку не выносится мгновенный бан — вместо этого
применяется последовательность из 4 попыток (`WarningCounterService`):

1. **Попытка 1/4** — центральная табличка с предупреждением + простое убийство (`slay`).
2. **Попытка 2/4** — аналогично попытке 1.
3. **Попытка 3/4** — обнуление баланса в игровом магазине + `slay`.
4. **Попытка 4/4** — бан на `ban_duration_hours` часов (по умолчанию 168), кик с сервера,
   отмена матча в соревновательном режиме.

Счётчик хранится в `warnings.json` и сбрасывается, если игрок отыграл `warning_reset_after_clean_rounds`
раундов подряд без единого срабатывания детекторов.

## Структура проекта

```
SAC/
├── SAC.csproj
├── SACPlugin.cs             — точка входа плагина
├── Modules/                 — 17 алгоритмических модулей детекции
│   ├── IModule.cs
│   ├── AimbotModule.cs
│   ├── AimlockModule.cs
│   ├── SilentAimModule.cs
│   ├── InhumanAccuracyModule.cs
│   ├── IrregularBehaviorModule.cs
│   ├── AutoStrafeModule.cs
│   ├── BhopModule.cs
│   ├── HyperscrollModule.cs
│   ├── NullsModule.cs
│   ├── AntiAimModule.cs
│   ├── DllInjectionModule.cs
│   ├── DeSubtickingModule.cs
│   ├── DoubleTapModule.cs
│   ├── InvalidCvarModule.cs
│   ├── InvalidInputModule.cs
│   ├── NameChangerModule.cs
│   ├── SubtickSpamModule.cs
│   └── DetectionCommon.cs   — общие структуры данных для модулей
├── Services/
│   ├── ChatService.cs
│   ├── DataCollector.cs
│   ├── SACnetRegistry.cs
│   ├── ReportService.cs           — только игровое меню жалоб
│   ├── MassCheckService.cs
│   ├── BanService.cs              — бан/анбан, bans.json, отмена матча
│   ├── WarningService.cs          — предупреждение о сборе данных (MOTD)
│   ├── WarningCounterService.cs   — счётчик из 4 прогрессивных предупреждений
│   ├── SchizophreniaService.cs    — психологическое давление на читера
│   ├── SacKillService.cs          — показательное устранение ботом "SAC"
│   └── ConsentService.cs          — окно согласия на сбор данных
└── Config/
    ├── SacConfig.cs
    └── sac_config.json
```

Во время работы плагин автоматически создаёт рядом с собой каталог `dataset/`:

```
dataset/
├── raw/        — все события всех игроков
├── clean/      — события только от участников SACnet
├── cheat/      — маркеры обнаруженных читеров
├── warnings/   — события системы прогрессивных предупреждений
├── players/    — персональные журналы игроков (dataset/players/<anon_id>/)
├── demos/      — записи матчей (SourceTV, .dem)
└── meta/       — метаданные матчей (включая ссылку на файл демки)
```

## Зависимости

- [`CounterStrikeSharp.API`](https://www.nuget.org/packages/CounterStrikeSharp.API) 1.0.305
- [`Newtonsoft.Json`](https://www.nuget.org/packages/Newtonsoft.Json) 13.0.3

## Датасет

SteamID никогда не хранится в открытом виде — только SHA-256 хеш с солью из конфигурации.
Формат — JSONL, ротация файлов по дням (`ГГГГ-ММ-ДД.jsonl`). Записи демок матчей (SourceTV)
привязываются к соответствующему `dataset/meta/match_<id>.json` через поле `demo_file`.

## Дорожная карта

1. **SAC 1.0** (этот репозиторий) — алгоритмический античит.
2. **SACnet** — закрытая сеть доверенных игроков.
3. **SAC 2.0** — SAC 1.0 + ИИ (DeepSeek R1 Distill 7B) для анализа накопленного датасета.

## Лицензия

Проект распространяется под лицензией [MIT](LICENSE).
