# PerformanceAudit summary: baseline-20261222-stage3

- generatedAt: 2026-12-23T00:48:29.7178081+03:00
- profile: Full; commit: 902fcea16bc0450314cf25cd080dce2f9e3232e7; buildId: 20261222-233131; dirtyContentFiles: 0
- stand: Assets/Scenes/Tests/TestArena.unity; unity 6000.5.7f1; build b84c045d9b43479b8fb4960bdef418df
- machine: AMD Ryzen 5 5600 6-Core Processor ; 12 cores; RAM 32693 MB; GPU NVIDIA GeForce RTX 4060 (7957 MB); OS Windows 11  (10.0.26300)
- screen: 1024x768; quality 0 (PC); vSync 0; targetFrameRate 0

## Groups (medians over repeats)

| scenario | N | pass | reps | frame p50/p95/p99/max | cpuMs p95 | gpuMs p95 | mainMs p95 | GC B/frame | shots |
|---|---|---|---|---|---|---|---|---|---|
| AiCombat | 100 | clean | 3 | 62.725/73.322/78.843/89.391 | 73.322 | 5.041 | 73.309 | 4363.13 | 2414 |
| AiCombat | 100 | cpu | 3 | 61.473/71.876/78.554/86.029 | 71.887 | 5.091 | 71.873 | 25584.44 | 2268 |
| AiCombat | 144 | clean | 3 | 80.881/104.509/110.755/118.507 | 104.504 | 5.277 | 104.487 | 71031.9 | 1334 |
| AiCombat | 144 | cpu | 3 | 81.295/104.814/118.996/126.643 | 104.814 | 5.315 | 104.8 | 73318.4 | 1192 |
| AiCombat | 2 | cpu | 3 | 1.194/1.878/5.442/8.454 | 1.879 | 0.393 | 1.735 | 16.971 | 53 |
| AiCombat | 24 | cpu | 3 | 5.076/10.579/12.476/16.498 | 10.593 | 1.938 | 10.581 | 172.514 | 561 |
| AiCombat | 48 | cpu | 3 | 10.846/25.348/29.82/37.619 | 25.439 | 3.429 | 25.426 | 1304.493 | 960 |
| Combat | 100 | clean | 3 | 30.999/39.843/46.214/54.758 | 39.849 | 4.696 | 39.831 | 3259.815 | 1787 |
| Combat | 100 | cpu | 3 | 30.044/37.684/45.601/55.264 | 37.692 | 5.502 | 37.67 | -2085.809 | 1799 |
| Combat | 144 | clean | 3 | 48.614/63.213/87.161/100.176 | 63.381 | 6.191 | 63.363 | 28405.76 | 3093 |
| Combat | 144 | cpu | 3 | 46.809/66.752/87.559/107.608 | 66.75 | 5.799 | 66.736 | 40879.09 | 3107 |
| Combat | 2 | cpu | 3 | 1.176/1.504/1.892/8.076 | 1.504 | 0.374 | 1.484 | 33.74 | 30 |
| Combat | 24 | cpu | 3 | 5.47/6.717/7.544/11.268 | 6.717 | 1.929 | 6.706 | 301.344 | 360 |
| Combat | 48 | cpu | 3 | 10.982/13.722/15.404/17.386 | 13.719 | 3.001 | 13.705 | 408.682 | 759 |
| FullFrameCombat | 100 | clean | 3 | 65.446/77.51/81.942/86.838 | 77.51 | 5.161 | 77.496 | 13902.38 | 2232 |
| FullFrameCombat | 100 | cpu | 3 | 66.804/78.107/85.782/94.935 | 78.102 | 5.128 | 78.083 | 39567.36 | 2241 |
| FullFrameCombat | 144 | clean | 3 | 82.9/108.79/118.897/130.818 | 108.79 | 5.325 | 108.776 | 72458.58 | 1294 |
| FullFrameCombat | 144 | cpu | 3 | 88.017/113.677/120.3/135.558 | 113.682 | 5.352 | 113.664 | 69847.58 | 1337 |
| Idle | 1 | cpu | 3 | 0.886/1.459/5.194/8.555 | 1.456 | 0.279 | 1.263 | 67.868 | 0 |
| Idle | 100 | clean | 3 | 14.689/16.659/18.188/24.361 | 16.659 | 3.076 | 16.643 | -121.814 | 0 |
| Idle | 100 | cpu | 3 | 14.738/16.618/17.794/20.735 | 16.614 | 2.574 | 16.6 | 273.887 | 0 |
| Idle | 144 | clean | 3 | 21.528/24.042/25.841/31.205 | 24.067 | 3.708 | 24.048 | -875.515 | 0 |
| Idle | 144 | cpu | 3 | 21.439/23.834/25.534/27.693 | 23.833 | 3.176 | 23.817 | -4630.261 | 0 |
| Idle | 24 | cpu | 3 | 4.174/5.013/5.491/7.79 | 5.014 | 0.97 | 4.999 | -187.478 | 0 |
| Idle | 48 | cpu | 3 | 7.756/8.825/9.448/10.901 | 8.827 | 1.63 | 8.811 | 311.549 | 0 |
| Move | 1 | cpu | 3 | 0.91/1.475/5.142/9.736 | 1.475 | 0.281 | 1.306 | 56.01 | 0 |
| Move | 100 | clean | 3 | 17.329/19.725/22.935/42.33 | 19.72 | 3.415 | 19.706 | -208.393 | 0 |
| Move | 100 | cpu | 3 | 21.544/27.595/34.86/63.939 | 27.593 | 5.605 | 27.578 | -2360.996 | 0 |
| Move | 144 | clean | 3 | 25.863/29.852/33.72/133.621 | 29.849 | 4.065 | 29.834 | 3676.173 | 0 |
| Move | 144 | cpu | 3 | 23.829/27.076/30.439/111.23 | 27.066 | 4.341 | 27.052 | 3489.185 | 0 |
| Move | 24 | cpu | 3 | 4.941/8.44/11.891/17.177 | 8.429 | 1.755 | 8.411 | 3.549 | 0 |
| Move | 48 | cpu | 3 | 9.758/16.07/21.464/40.535 | 16.061 | 4.115 | 16.039 | -573.082 | 0 |

## Top CPU buckets (median ms/frame)

- AiCombat n=100 clean: (no cpu sampler data)
- AiCombat n=100 cpu: aiTick=11.875ms, detectionTick=11.308ms, visionLateDetail=7.816ms, targetSelect=6.622ms, visionDeltaApply=4.745ms, visionApplyFrame=4.726ms, detectionAllyReports=4.65ms, tickContacts=4.118ms
- AiCombat n=144 clean: (no cpu sampler data)
- AiCombat n=144 cpu: detectionTick=15.884ms, aiTick=13.809ms, targetSelect=10.35ms, visionLateDetail=9.634ms, detectionAllyReports=8.534ms, visionDeltaApply=6.039ms, visionApplyFrame=6.016ms, scheduledScan=4.827ms
- AiCombat n=2 cpu: visionUpdate=0.043ms, weaponAim=0.018ms, aiTick=0.014ms, navDriver=0.013ms, visionLateDetail=0.012ms, animatorStance=0.011ms, visionScheduleDecision=0.011ms, handIk=0.011ms
- AiCombat n=24 cpu: visionUpdate=0.454ms, aiTick=0.288ms, visionLateDetail=0.267ms, weaponAim=0.148ms, visionScheduleDecision=0.123ms, handIk=0.11ms, presentationScheduler=0.096ms, fireControl=0.09ms
- AiCombat n=48 cpu: visionLateDetail=1.468ms, aiTick=1.282ms, visionUpdate=0.943ms, detectionTick=0.626ms, visionProbe=0.554ms, tickContacts=0.459ms, visionDeltaApply=0.327ms, visionApplyFrame=0.323ms
- Combat n=100 clean: (no cpu sampler data)
- Combat n=100 cpu: visionLateDetail=5.363ms, visionUpdate=3.14ms, visionScheduleDecision=1.658ms, visionDeltaApply=1.31ms, scheduledScan=1.298ms, engageDecide=1.258ms, visionApplyFrame=1.233ms, detectionTick=1.201ms
- Combat n=144 clean: (no cpu sampler data)
- Combat n=144 cpu: visionLateDetail=6.935ms, visionUpdate=5.32ms, detectionTick=5.001ms, tickContacts=4.236ms, visionScheduleDecision=3.113ms, scheduledScan=2.818ms, engageDecide=2.04ms, weaponReadyHands=1.406ms
- Combat n=2 cpu: visionUpdate=0.043ms, engageDecide=0.027ms, visionScheduleDecision=0.012ms, weaponAim=0.011ms, handIk=0.011ms, visionLateDetail=0.01ms, rtsSelection=0.01ms, animatorStance=0.009ms
- Combat n=24 cpu: visionUpdate=0.499ms, engageDecide=0.278ms, visionLateDetail=0.187ms, visionScheduleDecision=0.164ms, handIk=0.109ms, weaponAim=0.107ms, presentationScheduler=0.096ms, weaponReadyHands=0.069ms
- Combat n=48 cpu: visionUpdate=1.104ms, visionLateDetail=0.825ms, engageDecide=0.549ms, visionScheduleDecision=0.413ms, handIk=0.206ms, weaponAim=0.204ms, presentationScheduler=0.192ms, visionDeltaApply=0.16ms
- FullFrameCombat n=100 clean: (no cpu sampler data)
- FullFrameCombat n=100 cpu: aiTick=13.923ms, detectionTick=11.616ms, visionLateDetail=8.173ms, targetSelect=6.8ms, visionDeltaApply=5.398ms, visionApplyFrame=5.379ms, detectionAllyReports=4.793ms, tickContacts=4.036ms
- FullFrameCombat n=144 clean: (no cpu sampler data)
- FullFrameCombat n=144 cpu: detectionTick=17.804ms, aiTick=15.016ms, targetSelect=11.375ms, visionLateDetail=9.726ms, detectionAllyReports=9.559ms, visionDeltaApply=6.429ms, visionApplyFrame=6.407ms, scheduledScan=5.452ms
- Idle n=1 cpu: visionUpdate=0.025ms, rtsSelection=0.01ms, visionLateDetail=0.008ms, handIk=0.007ms, animatorStance=0.007ms, presentationScheduler=0.005ms, visionScheduleDecision=0.005ms, navDriver=0.004ms
- Idle n=100 clean: (no cpu sampler data)
- Idle n=100 cpu: visionUpdate=1.849ms, handIk=0.474ms, presentationScheduler=0.441ms, visionLateDetail=0.435ms, visionScheduleDecision=0.413ms, animatorStance=0.272ms, navDriver=0.18ms, equippedWeaponPose=0.137ms
- Idle n=144 clean: (no cpu sampler data)
- Idle n=144 cpu: visionUpdate=2.71ms, handIk=0.689ms, visionLateDetail=0.662ms, presentationScheduler=0.654ms, visionScheduleDecision=0.618ms, animatorStance=0.396ms, navDriver=0.263ms, equippedWeaponPose=0.197ms
- Idle n=24 cpu: visionUpdate=0.413ms, handIk=0.119ms, visionLateDetail=0.107ms, visionScheduleDecision=0.1ms, presentationScheduler=0.098ms, animatorStance=0.064ms, visionOccluderTrack=0.05ms, navDriver=0.042ms
- Idle n=48 cpu: visionUpdate=0.843ms, handIk=0.234ms, visionLateDetail=0.208ms, presentationScheduler=0.198ms, visionScheduleDecision=0.196ms, animatorStance=0.13ms, navDriver=0.085ms, equippedWeaponPose=0.058ms
- Move n=1 cpu: visionUpdate=0.024ms, rtsSelection=0.01ms, navDriver=0.009ms, visionLateDetail=0.008ms, handIk=0.007ms, animatorStance=0.006ms, visionScheduleDecision=0.004ms, navAnimatorPush=0.004ms
- Move n=100 clean: (no cpu sampler data)
- Move n=100 cpu: visionUpdate=2.105ms, navDriver=0.59ms, presentationScheduler=0.558ms, handIk=0.547ms, visionLateDetail=0.508ms, visionScheduleDecision=0.458ms, animatorStance=0.299ms, navAnimatorPush=0.255ms
- Move n=144 clean: (no cpu sampler data)
- Move n=144 cpu: visionUpdate=2.461ms, navDriver=0.703ms, handIk=0.65ms, visionScheduleDecision=0.589ms, presentationScheduler=0.586ms, visionLateDetail=0.579ms, animatorStance=0.358ms, navAnimatorPush=0.314ms
- Move n=24 cpu: visionUpdate=0.442ms, handIk=0.125ms, navDriver=0.121ms, visionLateDetail=0.113ms, presentationScheduler=0.109ms, visionScheduleDecision=0.101ms, visionOccluderTrack=0.071ms, animatorStance=0.067ms
- Move n=48 cpu: visionUpdate=0.999ms, navDriver=0.27ms, presentationScheduler=0.251ms, handIk=0.249ms, visionLateDetail=0.237ms, visionScheduleDecision=0.217ms, animatorStance=0.149ms, navAnimatorPush=0.125ms

## Top alloc buckets (median bytes/frame)

- AiCombat n=100 clean: (no alloc sampler data)
- AiCombat n=100 cpu: (no alloc sampler data)
- AiCombat n=144 clean: (no alloc sampler data)
- AiCombat n=144 cpu: (no alloc sampler data)
- AiCombat n=2 cpu: (no alloc sampler data)
- AiCombat n=24 cpu: (no alloc sampler data)
- AiCombat n=48 cpu: (no alloc sampler data)
- Combat n=100 clean: (no alloc sampler data)
- Combat n=100 cpu: (no alloc sampler data)
- Combat n=144 clean: (no alloc sampler data)
- Combat n=144 cpu: (no alloc sampler data)
- Combat n=2 cpu: (no alloc sampler data)
- Combat n=24 cpu: (no alloc sampler data)
- Combat n=48 cpu: (no alloc sampler data)
- FullFrameCombat n=100 clean: (no alloc sampler data)
- FullFrameCombat n=100 cpu: (no alloc sampler data)
- FullFrameCombat n=144 clean: (no alloc sampler data)
- FullFrameCombat n=144 cpu: (no alloc sampler data)
- Idle n=1 cpu: (no alloc sampler data)
- Idle n=100 clean: (no alloc sampler data)
- Idle n=100 cpu: (no alloc sampler data)
- Idle n=144 clean: (no alloc sampler data)
- Idle n=144 cpu: (no alloc sampler data)
- Idle n=24 cpu: (no alloc sampler data)
- Idle n=48 cpu: (no alloc sampler data)
- Move n=1 cpu: (no alloc sampler data)
- Move n=100 clean: (no alloc sampler data)
- Move n=100 cpu: (no alloc sampler data)
- Move n=144 clean: (no alloc sampler data)
- Move n=144 cpu: (no alloc sampler data)
- Move n=24 cpu: (no alloc sampler data)
- Move n=48 cpu: (no alloc sampler data)

## Warnings

- none
