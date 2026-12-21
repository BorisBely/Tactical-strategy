# Tactical Strategy (`My project 001`)

Тактическая стратегия/симуляция боя на Unity 6: отряды и отдельные юниты, AI (восприятие, укрытия, роли, выбор оружия), стрельба и баллистика, техника, здоровье и ранения, профиль игрока, лагерь (`BaseCamp`), инвентарь и подготовка миссий.

## Стек

- Unity `6000.5.7f1`
- URP `17.5.0`
- Input System `1.20.0`
- AI Navigation `2.0.14`
- Test Framework `1.7.0`
- Unity MCP (`com.coplaydev.unity-mcp`)

Зафиксированные версии и состав: `_Docs/ProjectVersions.md`.

## Ориентиры производительности

- 60 FPS в обычном режиме, не ниже 30 FPS в стресс-режиме;
- покадровые пути без managed-аллокаций и LINQ/делегатов/замыканий;
- контроль p95/p99/max кадра и тяжёлых тиков.

Точные целевые нагрузки и бюджеты фиксирует владелец (`_Docs/OPEN_ITEMS.md` `Q-01`).

## Запуск

1. Установить Unity `6000.5.7f1` через Unity Hub.
2. Открыть папку проекта.
3. Сцены: `Assets/Scenes/BaseCamp.unity` (лагерь/профиль), `Assets/Scenes/CombatArena.unity` (бой), `Assets/Scenes/SampleScene.unity`.

## Структура

```
Assets/_Scripts/   код игры: Unit, Camp, Profile, Inventory, Shooting, Combat, Health, Vehicle,
                   VehiclePhysics, Camera, UI, Audio, VisualLod и др.; Editor — редакторские утилиты
Assets/_Tests/     EditMode и PlayMode тесты
Assets/Scenes/     BaseCamp, CombatArena, SampleScene
Tools/             gate, проверка документации, офлайн-скрипты баланса и сборки ассетов
_Docs/             документация, планы, отчёты, ревью, метрики, журналы, источники
AGENTS.md          правила работы для агентов (авто-загрузка в opencode)
opencode.json      конфигурация opencode (Unity MCP, инструкции, права)
.opencode/         субагент reviewer и слэш-команды (/start, /gate, /review)
```

## Документация и работа над проектом

- `AGENTS.md` — единый короткий свод правил для агента: вход, работа, проверки, производительность, стиль, git, журналы, DoD.
- `_Docs/README.md` — карта документации; `_Docs/CURRENT_STATE.md` — короткий актуальный снимок (авто-инструкция opencode).
- `_Docs/DECISIONS.md`, `_Docs/OPEN_ITEMS.md`, `_Docs/TROUBLESHOOTING.md`, `_Docs/PERF_LOG.md`, `_Docs/SESSION_LOG.md` — живые журналы.
- `_Docs/process/PlanExecutionPolicy.md` — короткая памятка (прежний формальный процесс отменён).
- `_Docs/process/TestTierPolicy.md` — проверки соразмерно изменению (`targeted`/`quick`/`full`), `Long`, флаги `Tools/gate.ps1`.
- `_Docs/process/PerformancePolicy.md` — hot-path, модель обновления, замеры при оптимизации.
- `_Docs/process/ProjectCoordination.md` — общий лок машины (heavy/light); `_Docs/process/Navigation.md` — маршрутизация задач.
- `_Docs/plans/` — активные планы и дорожная карта; `_Docs/plans/archive/` — история.
- Стиль C#/Unity — `AGENTS.md` §5; авто-инструкция opencode — `_Docs/CURRENT_STATE.md`.

## Проверки

- `Tools/gate.ps1` — EditMode → разбор XML → PlayMode, сводка в `TestResults/gate/<время>/summary.json`; мелкая правка — `-Filter "<имя/область>"` (targeted), широкая — `-Tier quick`, полный `-Tier full` — только по прямому запросу владельца; правила — `_Docs/process/TestTierPolicy.md`.
- `Tools/check-docs.ps1` — проверка ссылок, обязательных документов и кодировки (для правок доков/структуры).
- Вручную: `Window → General → Test Runner`.
- Отчёты прогонов и baseline: `_Docs/Metrics/` (`README.md` внутри); отчёты пакетов: `_Docs/reports/` — по запросу/для крупных изменений.

Правило работы: изменение поведения и соответствующее обновление документации входят в один логический пакет и коммит; `git add/commit/pull/push` разрешены без отдельного запроса (см. `AGENTS.md`).
