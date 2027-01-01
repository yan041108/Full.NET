#!/usr/bin/env python3
"""对已通过会话回归的正式 OCI 候选运行 2K 读门禁。"""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory
import time
from types import SimpleNamespace
import urllib.parse

from oci_current_user import CurrentUserVerification, SessionContract
from oci_relational_upgrade import ADMIN, LABEL, await_condition, candidate_binding, image_id, run


ROOT = Path(__file__).resolve().parents[2]
LOAD = ROOT / "eng" / "load"
SUBNET = "172.31.97.0/24"
API_ADDRESS = "172.31.97.50"
PROVIDERS = ("PostgreSql", "Oracle")


def save(path, data):
    path.write_text(json.dumps(data, indent=2) + "\n")


def iso(milliseconds):
    return datetime.fromtimestamp(milliseconds / 1000, timezone.utc).isoformat(timespec="milliseconds").replace("+00:00", "Z")


def verify_prerequisites(candidate, output):
    for provider in PROVIDERS:
        receipt = json.loads((output / (provider + ".current-user.json")).read_bytes())
        if receipt["provider"] != provider or receipt["candidate"] != candidate:
            raise RuntimeError("current_user_capacity_candidate_mismatch")
        for mode in ("oci", "native"):
            evidence = receipt["sessions"][mode]
            if (evidence["tenantRead"] != 200 or evidence["foreignTenantHost"] != 403
                    or evidence["logout"] != 204 or evidence["revokedSession"] != 401
                    or evidence["projectedReadCount"] != 12 or evidence["apiStopExitCode"] != 0):
                raise RuntimeError("current_user_capacity_prerequisite_failed")


def warmup(output, env, k6):
    result_path = output / "warmup.json"
    command = [str(k6), "run", "--quiet", "--no-color", str(LOAD / "k6/scenarios/read-heavy.js")]
    warm = dict(env, FULLNET_LOAD_MODEL="closed_loop", FULLNET_READ_CLOSED_VUS="32",
                FULLNET_READ_REQUIRE_TARGET="0", FULLNET_READ_CALIBRATION_SECONDS="120",
                FULLNET_READ_SUMMARY_FILE=str(result_path))
    result = subprocess.run(command, env=warm, timeout=240, check=False)
    if result.returncode not in (0, 99) or not result_path.is_file():
        raise RuntimeError("current_user_capacity_warmup_incomplete")
    return result.returncode


def verify_telemetry(scenario, metrics, instance):
    if run("inspect", "--format", "{{.State.Running}}", metrics) != "true":
        raise RuntimeError("current_user_metrics_not_running: " + run("logs", metrics)[-1200:])
    address = scenario.address(metrics)
    if not address:
        raise RuntimeError("current_user_metrics_address_missing")
    endpoint = f"http://{address}:8428"
    metric = ('http_server_active_requests{job="Full.NET.Host.Api",http_request_method="GET",url_scheme="http",'
              f'instance="{instance}",database_provider="{scenario.provider}"' + "}")
    query = endpoint + "/api/v1/query?" + urllib.parse.urlencode({"query": metric})

    def ready():
        try:
            with scenario.client.open(query, timeout=5) as response:
                result = json.load(response)
            return result["status"] == "success" and bool(result["data"]["result"])
        except (OSError, ValueError, KeyError):
            return False

    await_condition(ready, "current_user_metrics_no_scoped_in_flight_series", 30)
    return endpoint


def measure(output, manifest, metrics, env, model):
    name = "formal-" + model
    mode = model + "_loop"
    manifest_path = output / (name + "-manifest.json")
    scope = dict(manifest, model=mode)
    save(manifest_path, scope)
    plan = ({"FULLNET_READ_CLOSED_VUS": "2150"} if model == "closed" else {
        "FULLNET_READ_OPEN_RATE": "4600", "FULLNET_READ_OPEN_PREALLOCATED_VUS": "2150",
        "FULLNET_READ_OPEN_MAX_VUS": "2300",
    })
    summary_path = output / (name + "-k6.json")
    execution_path = output / (name + "-execution.json")
    config_path = output / (name + "-k6-config.json")
    save(config_path, {})
    run_env = {key: val for key, val in env.items() if not re.match(r"^(K6_|FULLNET_READ_CALIBRATION_SECONDS$)", key, re.I)}
    run_env.update(plan, FULLNET_READ_REQUIRE_TARGET="1", FULLNET_LOAD_MODEL=mode,
                   FULLNET_READ_SUMMARY_FILE=str(summary_path))
    launched = time.time_ns() // 1_000_000
    result = subprocess.run([env["FULLNET_K6_EXE"], "run", "--quiet", "--no-color", "--include-system-env-vars",
                             "--config", str(config_path),
                             "--summary-trend-stats", "avg,p(50),p(95),p(99)",
                             str(LOAD / "k6/scenarios/read-heavy.js")],
                            env=run_env, capture_output=True, text=True, timeout=800, check=False)
    finished = time.time_ns() // 1_000_000
    errors = result.stderr.replace(env["FULLNET_READ_BEARER_TOKEN"], "[redacted]")[-4000:]
    (output / (name + "-k6.stderr.log")).write_text(errors)
    summary = json.loads(summary_path.read_bytes()) if summary_path.exists() else None
    execution = {"exitCode": result.returncode, "launchedAtMs": launched, "finishedAtMs": finished, "summary": summary}
    save(execution_path, execution)
    # 复用正式运行器的发生器门禁，分别保留原始 k6 回执与应用侧观测。
    evaluator = """
      import { readFileSync } from 'node:fs';
      import { assessGenerator } from './eng/load/run-read-capacity.mjs';
      const [run, scope] = process.argv.slice(1).map(file => JSON.parse(readFileSync(file, 'utf8')));
      const profile = JSON.parse(readFileSync('eng/load/profiles/2k.json', 'utf8'));
      console.log(JSON.stringify(assessGenerator(run.summary, run, scope, profile)));
    """
    assessment = subprocess.run(["node", "--input-type=module", "-e", evaluator, str(execution_path), str(manifest_path)],
                                cwd=ROOT, capture_output=True, text=True, timeout=15, check=True)
    generator = json.loads(assessment.stdout)
    report = {"result": generator["result"], "generator": generator, "k6": execution}
    save(output / (name + "-report.json"), report)
    if generator["result"] == "Incomplete" or not summary or summary["scenarioStartedAtMs"] is None:
        if errors:
            print(errors, flush=True)
        raise RuntimeError(f"current_user_capacity_incomplete_{mode}: {generator.get('reason')}, k6 exit {result.returncode}")
    duration = re.fullmatch(r"([1-9]\d*)([smh])", summary["generatorPlan"]["duration"])
    if duration is None:
        raise RuntimeError("current_user_capacity_invalid_steady_duration")
    start = summary["scenarioStartedAtMs"]
    end = start + int(duration[1]) * {"s": 1000, "m": 60_000, "h": 3_600_000}[duration[2]]
    if end > finished:
        raise RuntimeError("current_user_capacity_steady_window_incomplete")
    save(manifest_path, dict(scope, startUtc=iso(start), endUtc=iso(end)))
    observation = subprocess.run(["node", str(LOAD / "read-in-flight.mjs"), str(manifest_path), metrics],
                                 capture_output=True, text=True, timeout=45, check=False)
    report["application"] = json.loads(observation.stdout)
    if generator["result"] == "LoadBudgetsMet":
        state = report["application"]["inFlightEvidence"]
        report["result"] = "SampledTargetAndLoadBudgetsMet" if state == "TargetObserved" else state
    save(output / (name + "-report.json"), report)
    if report["application"]["inFlightEvidence"] == "Incomplete":
        raise RuntimeError("current_user_capacity_in_flight_evidence_incomplete")
    print(f'current_user_2k: {manifest["provider"]} {mode} {report["result"]}', flush=True)
    return report["result"]


def execute(scenario, output, stage, k6):
    run("network", "create", "--internal", "--subnet", SUBNET,
        "--label", LABEL + "=" + scenario.network, scenario.network)
    scenario.start_database()
    scenario.migrate("new", "baseline", "--seed", "baseline")
    scenario.db.grant_runtime()
    relabel = stage / "relabel.yml"
    relabel.write_text("- source_labels: [service_name]\n  target_label: job\n"
                       "- source_labels: [service_instance_id]\n  target_label: instance\n")
    metrics = scenario.start(
        "metrics", "--memory", "512m", "--cpus", "1", "--mount",
        f"type=bind,source={relabel},target=/relabel.yml,readonly", image_id("victoriametrics/victoria-metrics:v1.159.0"),
        "-search.latencyOffset=0s", "-retentionPeriod=1d", "-storageDataPath=/victoria-metrics-data",
        "-opentelemetry.usePrometheusNaming", "-relabelConfig=/relabel.yml",
        "-opentelemetry.promoteAllResourceAttributes=false",
        "-opentelemetry.promoteResourceAttributes=service.name,service.instance.id,database.provider",
    )
    api = scenario.start_api("oci", metrics, None, capacity_address=API_ADDRESS)
    host = scenario.healthy(api)
    api_image = json.loads(run("inspect", api))[0]["Image"]
    if api_image != scenario.candidate["roles"]["api"]["imageId"]:
        raise RuntimeError("current_user_capacity_api_image_mismatch")
    contract = SessionContract(host)
    token, _ = contract.login(ADMIN, scenario.boot_password)
    contract.me(token)
    events = (json.loads(line) for line in run("logs", api).splitlines() if line.startswith("{"))
    instance = next(item["Instance"] for item in events if item.get("@mt", "").startswith("LoggingResource"))
    endpoint = verify_telemetry(scenario, metrics, instance)
    manifest = {"baseUrl": f"http://{host}:8080", "provider": scenario.provider,
                "profile": "2k", "apiInstances": [instance], "urlScheme": "http"}
    environment = dict(os.environ, FULLNET_K6_EXE=str(k6), FULLNET_READ_BEARER_TOKEN=token,
                       FULLNET_DB_PROVIDER=scenario.provider, FULLNET_LOAD_PROFILE="2k",
                       FULLNET_BASE_URL=manifest["baseUrl"])
    docker_cpus = int(run("info", "--format", "{{.NCPU}}"))
    fixture = dict(manifest, candidate=scenario.candidate, hostedLogicalCpuCount=os.cpu_count(),
                   dockerMemoryBytes=int(run("info", "--format", "{{.MemTotal}}")),
                   apiCpuLimit=min(8, docker_cpus), databaseCpuLimit=2,
                   initialContainers=run("stats", "--no-stream", "--format", "{{json .}}",
                                         api, scenario.network + "-db").splitlines())
    save(output / "scope.json", fixture)
    if warmup(output, environment, k6) != 0:
        save(output / "gate.json", {"result": "WarmupBudgetFailed", "capacityStatus": "Capacity-not-verified"})
        return
    closed = measure(output, manifest, endpoint, environment, "closed")
    opened = None
    if closed == "SampledTargetAndLoadBudgetsMet":
        opened = measure(output, manifest, endpoint, environment, "open")
    fixture["finalContainers"] = run("stats", "--no-stream", "--format", "{{json .}}",
                                     api, scenario.network + "-db").splitlines()
    save(output / "scope.json", fixture)
    save(output / "gate.json", {"closed": closed, "open": opened, "capacityStatus": "Capacity-not-verified"})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--import-receipt", required=True, type=Path)
    parser.add_argument("--candidate", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--k6", required=True, type=Path)
    parser.add_argument("--provider", required=True, choices=PROVIDERS)
    args = parser.parse_args()
    candidate = candidate_binding(args.import_receipt, args.candidate)
    verify_prerequisites(candidate, args.output)
    output = args.output / ("2k-" + args.provider)
    output.mkdir()
    scenario = CurrentUserVerification(SimpleNamespace(controller=None), args.provider, {"candidate": candidate})
    with TemporaryDirectory(dir=args.output.parent) as directory:
        try:
            execute(scenario, output, Path(directory), args.k6.resolve(strict=True))
        finally:
            scenario.close()


if __name__ == "__main__":
    main()
