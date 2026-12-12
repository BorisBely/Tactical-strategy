# Perf baseline перед внедрением Fog of War

> Дата: 2026-12-12
> Ветка: `main` (состояние до fog-of-war)
> Сборка: `Builds/PerfBench/PerfBench.exe`, Development

## Условия замера

- Unity 6000.5.7f1, Windows, Direct3D 12
- CPU: AMD Ryzen 5 5600 (6-Core), GPU: NVIDIA GeForce RTX 4060 (8 GB)
- Сцена: `Assets/Scenes/Tests/TestArena.unity`, 24 юнита
- Warmup 5 s, Measure 15 s, `-perfBenchSamplers 0`
- Разрешение окна плеера: 1024×768, quality `PC`, vSync off
- Инструмент: `PerfBenchRunner` (JSON: `WorkingFiles/FogOfWarPerf/Baseline/`)

## Результаты (среднее по прогонам)

| Режим | Прогонов | Frame avg, ms | Frame p95, ms | GPU avg, ms | GPU p95, ms | RenderThread avg, ms | GC delta/frame, B |
|---|---:|---:|---:|---:|---:|---:|---:|
| Idle 24 | 3 | 4.95 | 6.02 | 0.671 | 0.709 | 0.630 | 69 |
| Move 24 | 2 | 5.71 | 6.93 | 0.683 | 0.716 | 0.662 | 133 |
| Combat 24 | 2 | 4.71 | 5.99 | 0.656 | 0.722 | 0.654 | 175 |
| AiCombat 24 | 2 | 4.04 | 6.16 | 0.639 | 0.710 | 0.738 | -59 |

## Сырые прогоны

| Прогон | Frames | Avg, ms | P50 | P95 | P99 | GPU avg | GPU p95 |
|---|---:|---:|---:|---:|---:|---:|---:|
| idle24_1 | 2931 | 5.12 | 5.05 | 6.29 | 7.06 | 0.673 | 0.720 |
| idle24_2 | 3104 | 4.83 | 4.80 | 5.87 | 6.48 | 0.668 | 0.709 |
| idle24_3 | 3072 | 4.88 | 4.85 | 5.89 | 6.38 | 0.671 | 0.699 |
| move24_1 | 2685 | 5.59 | 5.55 | 6.75 | 7.34 | 0.694 | 0.732 |
| move24_2 | 2571 | 5.84 | 5.76 | 7.12 | 8.67 | 0.672 | 0.699 |
| combat24_1 | 3142 | 4.78 | 4.69 | 6.09 | 7.14 | 0.653 | 0.736 |
| combat24_2 | 3229 | 4.65 | 4.56 | 5.90 | 7.01 | 0.658 | 0.707 |
| aicombat24_1 | 3645 | 4.12 | 3.91 | 6.53 | 8.43 | 0.633 | 0.699 |
| aicombat24_2 | 3785 | 3.97 | 3.81 | 5.79 | 7.74 | 0.644 | 0.721 |

## Как воспроизвести

```powershell
Unity.exe -batchmode -quit -projectPath "<project>" `
  -executeMethod PerfBenchBuild.BuildWindows `
  -logFile "<project>/Logs/perfbench_build.log"

Builds/PerfBench/PerfBench.exe -perfBench -perfBenchMode Idle `
  -perfBenchUnits 24 -perfBenchWarmup 5 -perfBenchMeasure 15 `
  -perfBenchOutput "<out>.json"
```

Режимы: `Idle`, `Move`, `Combat`, `AiCombat`.
