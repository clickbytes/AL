"""CG05: direct caller and impact evidence compared with the SoftwareGraph packet."""
import json
from cli import REFERENCE
from contract import complete, group, location, require


def verify_packet(packet, oracle, stamp, identity, affected):
    source = json.loads(REFERENCE.read_bytes())
    task = next(item for item in source["records"] if item["id"] == oracle["task"])
    result = packet["result"]
    require(packet["task"] == task and packet["snapshot"] == source["snapshot"]
            and task["status"] == "PLANNED" and not task["evidence"], "TASK_CHANGED")
    require(result["id"] == task["id"] and result["criteria"] == oracle["criteria"]
            and result["symbol"] == oracle["symbol"]["name"] and result["expectedIndex"] == stamp,
            "WRONG_TASK")
    impact = result["impact"]
    require(impact["status"] == "MATCH", f"ADAPTER_{impact['status']}")
    require(location(impact["symbol"]) == location(oracle["symbol"])
            and impact["localNodeId"] == identity, "WRONG_SYMBOL")
    require(sorted(map(location, impact["affected"])) == affected, "IMPACT_MISMATCH")
    require(list(map(location, result["suggestedTests"])) == [location(oracle["test"])], "WRONG_TEST")
    require([r["operation"] for r in packet["calls"]] == ["status", "query", "impact", "status"]
            and all(r["exitCode"] == 0 and not r["stderr"].strip() for r in packet["calls"]), "BAD_TRACE")


def check(cli, oracle, stamp):
    source, test = location(oracle["symbol"]), location(oracle["test"])
    file, _, _, name = source
    packet = cli.suggest(oracle, stamp)
    query = cli.read("query", name, "--limit", "10")
    matches = [r["node"] for r in query if r["node"]["name"] == name]
    require(len(matches) == 1 and location(matches[0]) == source, "QUERY_MISMATCH")
    identity = matches[0]["id"]
    callers = cli.read("callers", name, "--file", file)
    complete(callers, name, file)
    key, related, edges = group(callers, source, "callers")
    require(key == identity and any(e["kind"] == "calls" and e["target"] == key
            and related[e["source"]] == test and e["line"] == oracle["testCallLine"] for e in edges),
            "DIRECT_TEST_EDGE_MISSING")
    report = cli.read("impact", name, "--file", file)
    complete(report, name, file)
    require(not report["ambiguous"] and len(report["targets"]) == 1
            and report["targets"][0]["id"] == identity and location(report["targets"][0]) == source,
            "IMPACT_TARGET_MISMATCH")
    affected = sorted(map(location, report["affected"]))
    require(len(affected) == report["nodeCount"] and test in affected, "MISSING_AFFECTED_TEST")
    verify_packet(packet, oracle, stamp, identity, affected)
    return {"status": "PASS", "task": oracle["task"], "symbol": source,
            "test": test, "affected": affected, "localNodeId": identity}
