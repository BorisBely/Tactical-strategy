# Журнал ошибок и ловушек (`TROUBLESHOOTING`)

> Append-only. Каждый нетривиальный баг/ловушка: симптом → причина → фикс → тест-фиксатор, чтобы не наступить повторно.

## Формат записи

```markdown
## YYYY-MM-DD — Краткое имя

- **Симптом:**
- **Причина:**
- **Фикс:**
- **Тест-фиксатор / доказательство:**
- **Статус:** open | closed
```

---

## 2026-12-17 — `opencode.json` отсутствовал в репозитории

- **Симптом:** конфигурация opencode (инструкции, права на опасные git-команды, MCP Unity) не воспроизводилась на другой машине; файла `opencode.json` в корне не было.
- **Причина:** путь `/opencode.json` был указан в `.gitignore`.
- **Фикс:** строка `/opencode.json` удалена из `.gitignore`; `opencode.json` создан и версионируется (ADR-0001, ADR-0003).
- **Доказательство:** `opencode.json`, `.gitignore`, `Tools/check-docs.ps1`.
- **Статус:** closed

## 2026-12-17 — `Tools/gate.ps1` не запускается при открытом Unity Editor

- **Симптом:** `Tools/gate.ps1` запускает `Unity.exe -batchmode`, но процесс сразу завершается с кодом 1, `test result XML not found` (`summary.json` с `success=false`).
- **Причина:** открытый Unity Editor на этом же проекте держит блокировку проекта; второй batchmode-инстанс не запускается.
- **Фикс:** закрыть Unity Editor перед запуском gate; EditMode и PlayMode запускать последовательно, артефакты проверять по XML/`summary.json`.
- **Тест-фиксатор:** повторный запуск `Tools/gate.ps1` при закрытом редакторе — см. `_Docs/CURRENT_STATE.md`.
- **Статус:** closed

## 2026-12-17 — Рантайм-логи редакторских утилит в `Assets/_Docs/Logs`

- **Симптом:** после переноса планов и источников из `Assets/_Docs` папка `Assets/_Docs` остаётся нужной проекту.
- **Причина:** редакторские утилиты пишут логи и отчёты в `Assets/_Docs/Logs/...` (константы в `PlayVerificationRunner`, `RecoilPlayBaselineProtocol`, `WeaponBalanceReportEditor`, `WeaponRecoilContractReportEditor` и др.); путь закрыт в `.gitignore` (`/Assets/_Docs/Logs/`).
- **Фикс:** `Assets/_Docs/Logs/` не удалять и не коммитить; документация проекта живёт в корневом `_Docs/`; `Assets/_Docs.meta` оставлен, чтобы Unity не создавал новый GUID папки.
- **Тест-фиксатор / доказательство:** `.gitignore` (`/Assets/_Docs/Logs/`, `/Assets/_Docs/Logs.meta`); `_Docs/README.md` §6.
- **Статус:** closed

## 2026-12-17 — `gate.ps1`: `changedTestFiles` пуст при изменённых тестах

- **Симптом:** полный `Tools/gate.ps1` (`20261217-133653`) при модифицированных тест-файлах WIP напечатал `Changed test files vs HEAD: none`, в `summary.json` — `changedTestFiles: []`.
- **Причина:** в `Tools/gate.ps1` стоит `$ErrorActionPreference = "Stop"`, а `git diff` в этом проекте пишет в stderr предупреждения `LF will be replaced by CRLF`; Windows PowerShell 5.1 превращает такой stderr в terminating error, его глотал `catch { }`, и список оставался пустым. В исходном voxel-проекте предупреждений не было, дефект проявился после адаптации.
- **Фикс:** в блоке сбора изменённых тестов и в `Tools/check-docs.ps1` (блок `git status`) локально включается `ErrorActionPreference = "Continue"` с восстановлением в `finally`; из вывода git берутся только строки (`-is [string]`), пустые отбрасываются.
- **Тест-фиксатор / доказательство:** `Tools/gate.ps1 -EditModeOnly -Filter GroupFormationLayoutTests` — `TestResults/gate/20261217-143355/summary.json`: `changedTestFiles` = `Assets/_Tests/EditMode/BaseCampSceneTests.cs`, `Assets/_Tests/PlayMode/CampCinematicCameraPlayModeTests.cs` (WIP владельца), EditMode 19/19 passed, exit 0.
- **Статус:** closed

## 2026-12-17 — Полный PlayMode gate долгий и оставляет большой XML/лог

- **Симптом:** полный `Tools/gate.ps1` (`20261217-133653`) шёл ~54 минуты (PlayMode 13:37:51–14:31:12); `playmode.xml` ~10.8 МБ, `playmode.log` ~15 МБ; EditMode при этом прошёл за ~1 минуту.
- **Причина:** PlayMode-тесты `FacingBoneMatrixDiagnosticsTests`/`FacingContinuityTests` долгие и пишут много диагностических логов (в XML попадает вывод тестов), плюс параллельный Unity-прогон на другом проекте отнимал CPU.
- **Фикс/обход:** закладывать время на полный PlayMode gate; не запускать параллельно с другими тяжёлыми Unity-прогонами; для быстрых проверок использовать `-Filter` или `-EditModeOnly`; артефакты не коммитить целиком (baseline XML — в `_Docs/Metrics/baseline/`, логи — в `TestResults/`, gitignored).
- **Тест-фиксатор / доказательство:** `TestResults/gate/20261217-133653/summary.json`; копии XML — `_Docs/Metrics/baseline/`.
- **Статус:** closed (документированная ловушка)
