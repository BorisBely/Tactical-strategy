# PerformanceAudit summary: smoke-20261222-stage2

- generatedAt: 2026-12-22T22:46:43.8579808+03:00
- profile: Smoke; commit: edde8846d7521eaf2c227cdcfd85a47931129a39; buildId: 20261222-224146; dirtyContentFiles: 0
- stand: Assets/Scenes/Tests/TestArena.unity; unity 6000.5.7f1; build db77e3f88bd04fad881a5e2b3d412e73
- machine: AMD Ryzen 5 5600 6-Core Processor ; 12 cores; RAM 32693 MB; GPU NVIDIA GeForce RTX 4060 (7957 MB); OS Windows 11  (10.0.26300)
- screen: 1024x768; quality 0 (PC); vSync 0; targetFrameRate 0

## Groups (medians over repeats)

| scenario | N | pass | reps | frame p50/p95/p99/max | cpuMs p95 | gpuMs p95 | mainMs p95 | GC B/frame | shots |
|---|---|---|---|---|---|---|---|---|---|
| AiCombat | 24 | cpu | 1 | 8.542/11.738/13.256/19.134 | 11.735 | 2.602 | 11.722 | -96.539 | 866 |
| Combat | 24 | cpu | 1 | 6.12/7.623/8.657/12.205 | 7.62 | 2.019 | 7.608 | -136.956 | 478 |
| Idle | 24 | cpu | 1 | 4.094/4.97/5.544/9.902 | 4.972 | 1.364 | 4.96 | -91.361 | 0 |
| Move | 24 | cpu | 1 | 4.546/5.424/5.949/14.157 | 5.424 | 1.776 | 5.411 | -234.54 | 0 |

## Top CPU buckets (median ms/frame)

- AiCombat n=24 cpu: aiTick=0.609ms, visionUpdate=0.545ms, fireControl=0.374ms, visionLateDetail=0.354ms, weaponAim=0.306ms, navDriver=0.183ms, visionScheduleDecision=0.174ms, visionDeltaApply=0.144ms
- Combat n=24 cpu: visionUpdate=0.513ms, engageDecide=0.247ms, visionLateDetail=0.201ms, visionScheduleDecision=0.167ms, weaponAim=0.118ms, handIk=0.104ms, fireControl=0.07ms, visionOccluderTrack=0.046ms
- Idle n=24 cpu: visionUpdate=0.411ms, handIk=0.116ms, visionLateDetail=0.1ms, visionScheduleDecision=0.099ms, visionOccluderTrack=0.047ms, navDriver=0.042ms, weaponAim=0.016ms, visionScopeScanTick=0.004ms
- Move n=24 cpu: visionUpdate=0.401ms, handIk=0.118ms, navDriver=0.11ms, visionLateDetail=0.1ms, visionScheduleDecision=0.095ms, visionOccluderTrack=0.06ms, navAnimatorPush=0.053ms, weaponAim=0.011ms

## Top alloc buckets (median bytes/frame)

- AiCombat n=24 cpu: (no alloc sampler data)
- Combat n=24 cpu: (no alloc sampler data)
- Idle n=24 cpu: (no alloc sampler data)
- Move n=24 cpu: (no alloc sampler data)

## Warnings

- none
