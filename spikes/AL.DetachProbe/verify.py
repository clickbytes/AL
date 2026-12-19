"""Independent check of reconnect evidence. Pair with the VT replay of the published executable."""
import base64
import hashlib
import json
from pathlib import Path
import re
import sys
import uuid

ROOT = Path(__file__).resolve().parents[2]
CAPACITY = 8192
TICK = re.compile(rb"DETACH-TICK:(\d{8}):READY")
ACK = re.compile(rb"DETACH-ACK:(\d+):([a-zA-Z]):DONE")


def require(ok, label):
    if not ok:
        raise ValueError(label)


def digest(blob):
    return hashlib.sha256(blob).hexdigest()


def check_job(policy):
    require(policy["MaxProcesses"]==2 and policy["KillOnClose"] is True and
            policy["HardCap"] is True and policy["CommitBytes"]==384*1024**2 and
            policy["CpuRate"]==500, "job policy")


def tick_at(data, pos):
    require(0 < pos <= len(data), "tick offset")
    values = TICK.findall(data[max(0,pos-4096):pos])
    require(values, "no visible tick")
    return int(values[-1])


def snapshot(raw, obs, start):
    data = obs["Data"]
    screen = obs["Screen"]
    end = data["Offset"]
    first = max(0,end-CAPACITY)
    gap = max(0, first-start)
    require(0 <= start < end <= len(raw), "snapshot offset")
    require((first,gap)==(data["Earliest"],data["Missing"]), "gap")
    delta = base64.b64decode(data["Changes"],validate=True)
    require(delta==(b"" if gap else raw[start:end]), "delta differs")
    tick = tick_at(raw,end)
    require(screen["Tick"]==tick and 0 <= screen["History"] <= 100, "screen")
    require(len(screen["Lines"])==24 and all(len(x)==90 for x in screen["Lines"]), "dimensions")
    require(any(f"DETACH-TICK:{tick:08}:READY" in line for line in screen["Lines"]), "tick not on screen")
    return end, tick, gap


def reject(d, ref, index):
    key = ["version","identity","identity","cursor","sequence"][index]
    r = d["Request"]
    require(d["Status"]==key and not d["Killed"] and d["Exit"]==9 and
            all(d[x] is None for x in ("Receipt","Welcome","Echo","Applied")), "refusal leaked state")
    expected = dict(Version=1,Reference=ref,Offset=0,Step=1,Key="a")
    if index==0:
        expected["Version"]=2
    elif index==1:
        expected["Reference"]=ref|{"Generation":2}
    elif index==2:
        changed = r["Reference"]["Session"]
        require(changed!=ref["Session"] and uuid.UUID(changed).int!=0,"same session")
        expected["Reference"]=ref|{"Session":changed}
    elif index==3:
        expected["Offset"]=2147483647
    else:
        expected["Step"]=0
    require(r==expected,"incorrect negative request")


def session(trace, raw, brief):
    names=["admit","session"]+["refusal"]*5+["return"]*(3 if brief else 31)+["stop"]
    require([x["Kind"] for x in trace]==names, "event order")
    admit, start, *clients, stop = [x["Data"] for x in trace]
    ref = start["Reference"]
    require(start["Brief"] is brief and ref["Generation"]==1 and uuid.UUID(ref["Session"]).int>0, "generation")
    require(admit["Process"]==ref["Shell"] and stop["Owner"]==ref["Owner"],"tree")
    check_job(admit["Settings"])
    check_job(stop["Policy"])
    require((stop["Root"],stop["Child"],stop["Active"])==(79,79,0) and
            0 < stop["Bytes"] <= len(raw) <= 2097152,"cleanup")
    ids = [ref[k] for k in ("Owner","Shell","Child")]
    require(len({x["Pid"] for x in ids})==3 and all(int(x["Born"])>0 for x in ids),"identity")
    require(f'AL-CHILD:{ref["Child"]["Pid"]}:{ref["Child"]["Born"]}:READY'.encode() in raw,"child")
    ticks = [int(x) for x in TICK.findall(raw)]
    require(ticks==list(range(1,len(ticks)+1)), "lost or duplicated output")
    visitors = [x if i<5 else x["Client"] for i,x in enumerate(clients)]
    require(len({(v["Pid"],int(v["Born"])) for v in visitors})==len(clients),"duplicate visitor")
    for i, bad in enumerate(clients[:5]):
        reject(bad,ref,i)
    returns = clients[5:]
    gaps, times, histories = [], [], []
    offset = previous = 0
    for i,r in enumerate(returns):
        target = [0,3,42][i] if brief else i//2*120+i%2*10
        require(r["Index"]==i and r["Target"]==target and target <= r["At"] <= target+5,"schedule")
        c = r["Client"]
        key = "abcdefghijklmnopqrstuvwxyzABCDE"[i]
        require(c["Status"]=="ok" and c["Request"]==dict(Version=1, Reference=ref, Offset=offset,
                Step=i+1, Key=key), "session or cursor")
        pos, tick, gap = snapshot(raw,c["Welcome"],offset)
        require(tick>=previous and bool(gap)==(i>0 and i%2==0),"continuity or expected gap")
        require(c["Receipt"]==dict(Client=c["Pid"],Offset=pos,Tick=tick,Key=key,Step=i+1),"receipt")
        echo = c["Echo"]
        applied, updated, lost = snapshot(raw,echo["State"],pos)
        marker = f"DETACH-ACK:{i+1}:{key}:DONE"
        require(echo["Marker"]==marker and marker.encode() in raw[pos:applied] and
                any(marker in line for line in echo["State"]["Screen"]["Lines"]), "live response")
        require(c["Applied"]==applied and not lost and tick<=updated<=r["AtExit"]<r["Detached"],"post-exit progress")
        if "ExitOffset" in r:
            require(applied <= r["ExitOffset"] < r["DetachedOffset"] and
                    tick_at(raw,r["ExitOffset"])==r["AtExit"],"exit evidence")
        require(applied < r["DetachedOffset"] <= stop["Bytes"] and
                tick_at(raw,r["DetachedOffset"])==r["Detached"],"detached evidence")
        require(c["Killed"] is bool(i%2) and (c["Exit"]!=0)==bool(i%2),"exit")
        if not c["Killed"]:
            offset=applied
        previous=r["Detached"]
        gaps.append(gap)
        times.append(c["ElapsedMs"])
        histories.append(c["Welcome"]["Screen"]["History"])
    require(ACK.findall(raw)==[(str(i+1).encode(),v["Client"]["Request"]["Key"].encode())
                               for i,v in enumerate(returns)], "extra input")
    return dict(visits=len(returns),crashes=len(returns)//2,refusals=5,lastSeconds=returns[-1]["At"],
                bytes=len(raw),ticks=len(ticks),gaps=sum(x>0 for x in gaps),maxGap=max(gaps),
                history=max(histories),maxClientMs=max(times),
                privateRange=[fn(r["OwnerPrivate"] for r in returns) for fn in (min,max)],
                handleRange=[fn(r["OwnerHandles"] for r in returns) for fn in (min,max)])


def verify(folder):
    meta=json.loads((folder/"manifest.json").read_bytes())
    archive=folder/"sources.json"
    old=json.loads(archive.read_bytes()) if archive.exists() else {}
    for name,value in meta["inputs"].items():
        p=ROOT/name
        blob=old[p.name].encode("utf-8") if p.parent.name=="AL.DetachProbe" and p.name in old else p.read_bytes()
        require(digest(blob)==value,"input "+name)
    end=json.loads((folder/"end.json").read_bytes())
    trace=(folder/"trace.jsonl").read_bytes()
    raw=(folder/"pty.bin").read_bytes()
    require(end["exit"]==0 and digest(trace)==end["trace"] and digest(raw)==end["stream"],"integrity")
    require(meta["mode"] in ("pilot","long"),"mode")
    rows=[json.loads(l) for l in trace.splitlines()]
    if meta["mode"]=="long" or not old:
        require(all("ExitOffset" in r["Data"] for r in rows if r["Kind"]=="return"),"exit boundary")
        require(rows[-1]["Data"]["Diagnostic"] is None,"failed job query")
    return session(rows,raw,meta["mode"]=="pilot")


if __name__=="__main__":
    print(json.dumps(verify(Path(sys.argv[1])),indent=2))
