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

## 2026-12-18 — `AnimationClip` muscle-кривые: переиспользование `Keyframe` и `SetKey*TangentMode(Free)` пересчитывает наклоны

- **Симптом:** после переработки `Run_F.anim`/`SprintFwdLoop.anim` через `AnimationUtility.SetEditorCurve` записанные в/из наклоны ключей не совпадали (изломы до 10.8/с сохранялись), хотя в коде `inTangent = outTangent = slope`; при чтении `GetKeyLeftTangentMode` показывал `Free`.
- **Причина:** `Keyframe[]` из `curve.keys` унаследовал внутренний `tangentMode` исходных кривых; `AnimationUtility.SetKeyLeft/RightTangentMode(curve, i, Free)` на таком массиве пересчитывает наклоны по авто-правилам (tangentMode в YAML становился 1, авто-наклоны). Свежие `new Keyframe(time, value, inTangent, outTangent)` без вызова `SetKey*TangentMode` сохраняют заданные наклоны (tangentMode 0, inSlope == outSlope при чтении и после импорта).
- **Фикс:** в `Assets/_Scripts/Editor/RunSprintLoopClipRework.cs` кривые собираются только из новых `Keyframe(time, value, inTangent, outTangent)`; `SetKeyLeft/RightTangentMode` не вызываются.
- **Тест-фиксатор / доказательство:** `RunSprintClipAuditTests.CyclicCurves_HaveNoTangentKinksOrSeamBreaks` (макс. излом 0.000/с после фикса), `TestResults/gate/p3-run-sprint-audit2/editmode.xml` 5/5.
- **Статус:** closed

## 2026-12-18 — Параллельный batchmode Unity на том же проекте выходит с exit=1 и обрезанным логом

- **Симптом:** запуск `Tools/gate.ps1` или прямого `Unity.exe -batchmode -runTests ...` завершается за 2–3 с с кодом 1; `editmode.log` ~1 КБ, обрывается на «Successfully changed project path… Exiting without the bug reporter».
- **Причина:** в этот момент на том же проекте уже работал другой batchmode-инстанс Unity (параллельная задача/агент); второй экземпляр не получает проект и выходит до инициализации. Похоже на ловушку с открытым Editor, но процесс Editor может отсутствовать — виден только короткоживущий `Unity.exe`.
- **Фикс:** перед запуском убедиться, что процессов `Unity.exe` нет (подождать 3–5 с стабильного отсутствия), не запускать два прогона параллельно; ошибочный ранний выход распознавать по размеру лога/отсутствию XML.
- **Тест-фиксатор / доказательство:** артефакты `TestResults/gate/p2-run-sprint-probe`, `p3-run-sprint-probe`, `p3-run-sprint-audit2` (успешные после ожидания) и `TestResults/gate/20261218-001737/summary.json` (полный gate после освобождения проекта).
- **Статус:** closed (документированная ловушка)
