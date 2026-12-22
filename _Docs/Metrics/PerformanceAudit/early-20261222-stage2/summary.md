# PerformanceAudit summary: early-20261222-stage2

- generatedAt: 2026-12-22T23:19:10.5972738+03:00
- profile: Early; commit: f587e33ae9b80f0985eaee6cf1ac114c7ef2b17e; buildId: 20261222-224146; dirtyContentFiles: 0
- stand: Assets/Scenes/Tests/TestArena.unity; unity 6000.5.7f1; build db77e3f88bd04fad881a5e2b3d412e73
- machine: AMD Ryzen 5 5600 6-Core Processor ; 12 cores; RAM 32693 MB; GPU NVIDIA GeForce RTX 4060 (7957 MB); OS Windows 11  (10.0.26300)
- screen: 1024x768; quality 0 (PC); vSync 0; targetFrameRate 0

## Groups (medians over repeats)

| scenario | N | pass | reps | frame p50/p95/p99/max | cpuMs p95 | gpuMs p95 | mainMs p95 | GC B/frame | shots |
|---|---|---|---|---|---|---|---|---|---|
| AiCombat | 100 | clean | 3 | 58.033/70.24/74.59/80.121 | 70.24 | 5.131 | 70.228 | 12723.49 | 2189 |
| AiCombat | 100 | cpu | 3 | 60.069/70.895/79.304/85.272 | 70.9 | 4.627 | 70.884 | 16812.5 | 2252 |
| AiCombat | 144 | clean | 3 | 77.214/101.815/109.284/114.278 | 101.814 | 4.642 | 101.801 | 62826.84 | 1450 |
| AiCombat | 144 | cpu | 3 | 81.381/109.745/139.216/159.49 | 109.747 | 4.666 | 109.732 | 71087.6 | 1334 |
| Combat | 100 | clean | 3 | 28.992/37.51/41.986/48.944 | 37.537 | 5.28 | 37.525 | 1100.418 | 1795 |
| Combat | 100 | cpu | 3 | 30.96/40.627/47.855/64.762 | 40.627 | 5.066 | 40.613 | -1269.56 | 1792 |
| Combat | 144 | clean | 3 | 45.395/59.248/75.09/90.799 | 59.25 | 6.377 | 59.236 | 6913.815 | 3051 |
| Combat | 144 | cpu | 3 | 49.063/63.757/81.517/100.176 | 63.784 | 6.069 | 63.769 | 13913.89 | 3058 |
| Idle | 100 | clean | 3 | 14.117/15.831/17.404/23.881 | 15.852 | 3.317 | 15.836 | 1540.026 | 0 |
| Idle | 100 | cpu | 3 | 14.75/16.726/18.083/22.085 | 16.702 | 3.249 | 16.684 | 1032.4 | 0 |
| Idle | 144 | clean | 3 | 21.078/24.646/28.187/33.342 | 24.638 | 3.792 | 24.621 | 790.38 | 0 |
| Idle | 144 | cpu | 3 | 20.409/22.617/24.544/33.751 | 22.607 | 4.539 | 22.594 | 3248.115 | 0 |
| Move | 100 | clean | 3 | 16.148/18.409/20.601/38.849 | 18.359 | 3.624 | 18.348 | 1068.079 | 0 |
| Move | 100 | cpu | 3 | 17.11/20.29/25.066/39.763 | 20.29 | 4.126 | 20.276 | -919.804 | 0 |
| Move | 144 | clean | 3 | 25.14/30.64/34.961/110.429 | 30.638 | 4.593 | 30.623 | 7915.243 | 0 |
| Move | 144 | cpu | 3 | 24.635/28.564/32.945/114.733 | 28.565 | 4.465 | 28.552 | 5657.117 | 0 |

## Top CPU buckets (median ms/frame)

- AiCombat n=100 clean: (no cpu sampler data)
- AiCombat n=100 cpu: aiTick=11.891ms, detectionTick=11.067ms, visionLateDetail=7.672ms, targetSelect=6.576ms, visionDeltaApply=4.68ms, visionApplyFrame=4.662ms, detectionAllyReports=4.618ms, tickContacts=4.004ms
- AiCombat n=144 clean: (no cpu sampler data)
- AiCombat n=144 cpu: detectionTick=16.955ms, aiTick=14.309ms, targetSelect=11.183ms, visionLateDetail=9.778ms, detectionAllyReports=9.27ms, visionDeltaApply=6.115ms, visionApplyFrame=6.093ms, scheduledScan=5.692ms
- Combat n=100 clean: (no cpu sampler data)
- Combat n=100 cpu: visionLateDetail=5.526ms, visionUpdate=3.208ms, visionScheduleDecision=1.704ms, scheduledScan=1.368ms, visionDeltaApply=1.297ms, engageDecide=1.29ms, visionApplyFrame=1.218ms, detectionTick=1.216ms
- Combat n=144 clean: (no cpu sampler data)
- Combat n=144 cpu: visionLateDetail=7.086ms, visionUpdate=5.448ms, detectionTick=5.12ms, tickContacts=4.363ms, visionScheduleDecision=3.201ms, scheduledScan=2.937ms, engageDecide=2.047ms, visionDeltaApply=0.961ms
- Idle n=100 clean: (no cpu sampler data)
- Idle n=100 cpu: visionUpdate=1.854ms, handIk=0.463ms, visionLateDetail=0.421ms, visionScheduleDecision=0.411ms, navDriver=0.179ms, weaponAim=0.07ms, engageDecide=0.063ms, visionOccluderTrack=0.061ms
- Idle n=144 clean: (no cpu sampler data)
- Idle n=144 cpu: visionUpdate=2.578ms, handIk=0.661ms, visionLateDetail=0.602ms, visionScheduleDecision=0.593ms, navDriver=0.25ms, engageDecide=0.123ms, weaponAim=0.1ms, scheduledScan=0.065ms
- Move n=100 clean: (no cpu sampler data)
- Move n=100 cpu: visionUpdate=1.772ms, navDriver=0.484ms, handIk=0.468ms, visionLateDetail=0.417ms, visionScheduleDecision=0.401ms, navAnimatorPush=0.226ms, visionOccluderTrack=0.139ms, engageDecide=0.073ms
- Move n=144 clean: (no cpu sampler data)
- Move n=144 cpu: visionUpdate=2.488ms, navDriver=0.733ms, handIk=0.667ms, visionLateDetail=0.605ms, visionScheduleDecision=0.592ms, navAnimatorPush=0.317ms, engageDecide=0.15ms, visionOccluderTrack=0.146ms

## Top alloc buckets (median bytes/frame)

- AiCombat n=100 clean: (no alloc sampler data)
- AiCombat n=100 cpu: (no alloc sampler data)
- AiCombat n=144 clean: (no alloc sampler data)
- AiCombat n=144 cpu: (no alloc sampler data)
- Combat n=100 clean: (no alloc sampler data)
- Combat n=100 cpu: (no alloc sampler data)
- Combat n=144 clean: (no alloc sampler data)
- Combat n=144 cpu: (no alloc sampler data)
- Idle n=100 clean: (no alloc sampler data)
- Idle n=100 cpu: (no alloc sampler data)
- Idle n=144 clean: (no alloc sampler data)
- Idle n=144 cpu: (no alloc sampler data)
- Move n=100 clean: (no alloc sampler data)
- Move n=100 cpu: (no alloc sampler data)
- Move n=144 clean: (no alloc sampler data)
- Move n=144 cpu: (no alloc sampler data)

## Warnings

- none
