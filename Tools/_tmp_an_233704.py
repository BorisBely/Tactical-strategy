import json, math
from pathlib import Path
from scipy.spatial.transform import Rotation as SciR
import numpy as np

p = Path(r"d:\Unity project\My project 001\Assets\_DebugLogs\WeaponPoseCalibration\WeaponPoseCalib_20260810_233704.jsonl")
rows = [json.loads(l) for l in p.read_text(encoding="utf-8-sig").splitlines() if l.strip()]

def v(d):
	return np.array([d.get("x",0), d.get("y",0), d.get("z",0)], float)

def unity_eu(eu):
	x,y,z = eu
	return SciR.from_euler("YXZ", [y,x,z], degrees=True)

def metrics(r):
	er=r.get("rightHandToGripError",0)*1000
	el=r.get("leftHandToGripError",0)*1000
	ue=v(r.get("unitRootWorldEuler") or {})
	uf=unity_eu(ue).apply([0,0,1]); uf=uf/np.linalg.norm(uf)
	bf=v(r.get("barrelForward") or {}); bf=bf/max(np.linalg.norm(bf),1e-9)
	bfh=np.array([bf[0],0,bf[2]]); bfh/=max(np.linalg.norm(bfh),1e-9)
	ufh=np.array([uf[0],0,uf[2]]); ufh/=max(np.linalg.norm(ufh),1e-9)
	yaw=math.degrees(math.acos(np.clip(bfh@ufh,-1,1)))
	pitch=math.degrees(math.asin(np.clip(bf[1],-1,1)))
	h=float(v(r.get("barrelWorld") or {})[1]-v(r.get("unitRootWorld") or {})[1])
	wp=v(r.get("weaponLocalPos") or {}); ap=v((r.get("authoredReadyPos") if r.get("wantReady") else r.get("authoredNotReadyPos")) or {})
	dpos=float(np.linalg.norm(wp-ap)*1000)
	return er,el,yaw,pitch,h,dpos

print(f"samples={len(rows)} file=233704")
print(f"{'weapon':28s} posture          Rmm   Lmm   yaw   pit     H  dPos")
for r in sorted(rows, key=lambda x:(x['weapon'], x['posture'])):
	if 'Standing' not in r['posture']:
		continue
	er,el,yaw,pitch,h,dpos=metrics(r)
	print(f"{r['weapon'][12:]:28s} {r['posture']:16s} {er:5.1f} {el:5.1f} {yaw:5.1f} {pitch:5.1f} {h:5.2f} {dpos:5.1f}")
