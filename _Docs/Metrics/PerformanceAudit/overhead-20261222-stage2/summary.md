# PerformanceAudit summary: overhead-20261222-stage2

- generatedAt: 2026-12-22T22:53:05.2857119+03:00
- profile: Overhead; commit: edde8846d7521eaf2c227cdcfd85a47931129a39; buildId: 20261222-224146; dirtyContentFiles: 2
- stand: Assets/Scenes/Tests/TestArena.unity; unity 6000.5.7f1; build db77e3f88bd04fad881a5e2b3d412e73
- machine: AMD Ryzen 5 5600 6-Core Processor ; 12 cores; RAM 32693 MB; GPU NVIDIA GeForce RTX 4060 (7957 MB); OS Windows 11  (10.0.26300)
- screen: 1024x768; quality 0 (PC); vSync 0; targetFrameRate 0

## Groups (medians over repeats)

| scenario | N | pass | reps | frame p50/p95/p99/max | cpuMs p95 | gpuMs p95 | mainMs p95 | GC B/frame | shots |
|---|---|---|---|---|---|---|---|---|---|
| AiCombat | 100 | clean | 3 | 60.533/72.645/80.815/82.504 | 72.71 | 4.601 | 72.696 | 6189.511 | 2458 |
| AiCombat | 100 | cpu | 3 | 60.311/72.146/77.015/83.808 | 72.138 | 4.645 | 72.122 | 21433.7 | 2167 |
| AiCombat | 24 | clean | 3 | 5.158/10.547/12.57/16.847 | 10.559 | 2.262 | 10.545 | 63.925 | 564 |
| AiCombat | 24 | cpu | 3 | 5.041/10.363/12.244/17.915 | 10.368 | 2.033 | 10.356 | 1.214 | 560 |

## Top CPU buckets (median ms/frame)

- AiCombat n=100 clean: (no cpu sampler data)
- AiCombat n=100 cpu: aiTick=12.067ms, detectionTick=11.074ms, visionLateDetail=7.472ms, targetSelect=6.516ms, visionDeltaApply=4.581ms, visionApplyFrame=4.561ms, detectionAllyReports=4.535ms, tickContacts=4.125ms
- AiCombat n=24 clean: (no cpu sampler data)
- AiCombat n=24 cpu: visionUpdate=0.449ms, aiTick=0.29ms, visionLateDetail=0.245ms, weaponAim=0.139ms, visionScheduleDecision=0.12ms, handIk=0.11ms, fireControl=0.096ms, navDriver=0.082ms

## Top alloc buckets (median bytes/frame)

- AiCombat n=100 clean: (no alloc sampler data)
- AiCombat n=100 cpu: (no alloc sampler data)
- AiCombat n=24 clean: (no alloc sampler data)
- AiCombat n=24 cpu: (no alloc sampler data)

## Warnings

- none
