# PerformanceAudit summary: alloc-20261222-stage3

- generatedAt: 2026-12-23T00:58:29.2994825+03:00
- profile: Alloc; commit: 902fcea16bc0450314cf25cd080dce2f9e3232e7; buildId: 20261222-233131; dirtyContentFiles: 2
- stand: Assets/Scenes/Tests/TestArena.unity; unity 6000.5.7f1; build b84c045d9b43479b8fb4960bdef418df
- machine: AMD Ryzen 5 5600 6-Core Processor ; 12 cores; RAM 32693 MB; GPU NVIDIA GeForce RTX 4060 (7957 MB); OS Windows 11  (10.0.26300)
- screen: 1024x768; quality 0 (PC); vSync 0; targetFrameRate 0

## Groups (medians over repeats)

| scenario | N | pass | reps | frame p50/p95/p99/max | cpuMs p95 | gpuMs p95 | mainMs p95 | GC B/frame | shots |
|---|---|---|---|---|---|---|---|---|---|
| AiCombat | 100 | alloc | 3 | 60.881/72.27/76.268/81.236 | 72.271 | 5.039 | 72.257 | 9590.332 | 2190 |
| AiCombat | 24 | alloc | 3 | 5.035/10.389/12.172/16.774 | 10.387 | 1.949 | 10.375 | 434.963 | 544 |
| Combat | 100 | alloc | 3 | 31.025/39.282/47.707/56.891 | 39.276 | 4.835 | 39.263 | 2682.453 | 1799 |
| Combat | 24 | alloc | 3 | 6.123/7.534/8.482/12.689 | 7.534 | 1.955 | 7.521 | 2.536 | 361 |
| Idle | 100 | alloc | 3 | 14.858/16.871/18.095/22.174 | 16.871 | 3.099 | 16.856 | 746.123 | 0 |
| Idle | 24 | alloc | 3 | 4.164/4.93/5.414/7.46 | 4.932 | 1.506 | 4.92 | -123.498 | 0 |

## Top CPU buckets (median ms/frame)

- AiCombat n=100 alloc: (no cpu sampler data)
- AiCombat n=24 alloc: (no cpu sampler data)
- Combat n=100 alloc: (no cpu sampler data)
- Combat n=24 alloc: (no cpu sampler data)
- Idle n=100 alloc: (no cpu sampler data)
- Idle n=24 alloc: (no cpu sampler data)

## Top alloc buckets (median bytes/frame)

- AiCombat n=100 alloc: targetSelect=46932.805B, detectionTick=37345.882B, detectionAllyReports=28583.232B, visionDeltaApply=14552.556B, visionApplyFrame=14379.311B, visionLateDetail=10221.438B, raiseContacts=8483.666B, scheduledScan=5915.069B
- AiCombat n=24 alloc: targetSelect=107.852B, visionLateDetail=77.037B, visionApplyFrame=62.815B, visionDeltaApply=62.815B, detectionTick=49.893B, raiseContacts=49.893B, scheduledScan=5.926B, visionUpdate=1.195B
- Combat n=100 alloc: visionLateDetail=953.323B, visionDeltaApply=414.202B, scheduledScan=381.329B, detectionTick=372.364B, tickContacts=365.831B, visionScheduleDecision=335.307B, visionUpdate=335.307B, visionApplyFrame=295.859B
- Combat n=24 alloc: visionLateDetail=24.389B, visionUpdate=15.403B, visionScheduleDecision=15.403B, scheduledScan=15.403B
- Idle n=100 alloc: (no alloc sampler data)
- Idle n=24 alloc: (no alloc sampler data)

## Warnings

- none
