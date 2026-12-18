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
.opencode/         субагент reviewer и слэш-команды (/start, /gate, /review, /handoff, /audit)
```

## Документация и работа над проектом

- `AGENTS.md` — единый вход для агента: правила, маршрутизация, команды, протокол сессии.
- `_Docs/README.md` — карта документации; `_Docs/CURRENT_STATE.md` — где остановились.
- `_Docs/DECISIONS.md`, `OPEN_ITEMS.md`, `TROUBLESHOOTING.md`, `PERF_LOG.md`, `SESSION_LOG.md` — живые журналы.
- `_Docs/process/PlanExecutionPolicy.md` — как планировать и выполнять пакеты без упрощений.
- `_Docs/process/TestTierPolicy.md` — тиры тестов по стоимости (`quick`/`full`/`targeted`), `Long`, каденция полного прогона и приёмка.
- `_Docs/process/PerformancePolicy.md` — требования к замерам и оптимизациям.
- `_Docs/process/ProjectCoordination.md` — общий лок машины (heavy/light) для параллельной работы проектов; `_Docs/process/Navigation.md` — полная маршрутизация задач.
- `_Docs/plans/` — активные планы и дорожная карта; `_Docs/plans/archive/` — история.
- Стиль C#/Unity — `AGENTS.md` §11 (правила проекта — `AGENTS.md`; авто-инструкция opencode — `_Docs/CURRENT_STATE.md`).

## Проверки

- `Tools/gate.ps1` — gate: EditMode → разбор XML → PlayMode последовательно, сводка в `TestResults/gate/<время>/summary.json`; `-Tier quick|full` (default `full`), `-Filter` (targeted), авто-targeted Long по `Tools/test-tiers.json`; правила — `_Docs/process/TestTierPolicy.md`.
- `Tools/check-docs.ps1` — проверка ссылок, обязательных документов и кодировки.
- Вручную: `Window → General → Test Runner`.
- Отчёты прогонов и baseline: `_Docs/Metrics/` (`README.md` внутри), отчёты пакетов: `_Docs/reports/`.

Правило работы: изменение поведения и соответствующее обновление документации/журналов входят в один пакет и один коммит; `git add/commit/pull/push` разрешены без отдельного запроса (см. `AGENTS.md`).
