"""Build and run the complete approved local-project browser acceptance.

Call from PowerShell (or a Linux shell) with the existing Python/.NET setup.
Only the repository build and the harness's disposable synthetic data are used.
"""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time


def main():
    argparse.ArgumentParser(description=__doc__).parse_args()
    repo = Path(__file__).resolve().parents[2]
    evidence = Path(tempfile.mkdtemp(prefix="confectory-approved-")).resolve()
    probe_evidence = evidence / "probe"
    report = probe_evidence / "integrated-performance.json"
    print(f"Evidence directory: {evidence}", flush=True)
    print(f"Performance report (on success): {report}", flush=True)

    env = os.environ.copy()
    env["PYTHONIOENCODING"] = "utf-8"
    env["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"
    # Reuse the existing configured SDK executable, if supplied.
    dotnet = shutil.which(env.get("CONFECTORY_DOTNET") or "dotnet")
    status = {"success": False, "phase": "preflight", "passes": 0,
              "performance_lines": 0, "elapsed_seconds": 0,
              "evidence_directory": str(evidence), "performance_report": str(report)}
    started = time.monotonic()
    final_marker = False

    def run_stage(phase, command):
        nonlocal final_marker
        status["phase"] = phase
        print(f"Running {phase}...", flush=True)
        log_path = evidence / (phase + ".log")
        with log_path.open("w", encoding="utf-8") as log:
            # Capture the complete diagnostics but only print compact results.
            with subprocess.Popen(command, cwd=repo, env=env, stdout=subprocess.PIPE,
                                  stderr=subprocess.STDOUT, text=True, encoding="utf-8",
                                  errors="replace", bufsize=1) as child:
                try:
                    for line in child.stdout:
                        log.write(line)
                        log.flush()
                        if phase == "acceptance" and line.startswith(("PASS ", "PERF ")):
                            print(line.rstrip(), flush=True)
                            if line.startswith("PASS "):
                                status["passes"] += 1
                            else:
                                status["performance_lines"] += 1
                            if line.startswith("PASS approved inputs, exact revision,"):
                                final_marker = True
                    return child.wait()
                except KeyboardInterrupt:
                    # The consoles deliver Ctrl+C to the foreground children
                    # as well. Give their existing teardown paths time to run.
                    try:
                        child.wait(timeout=35)
                    except subprocess.TimeoutExpired:
                        child.terminate()
                        try:
                            child.wait(timeout=10)
                        except subprocess.TimeoutExpired:
                            child.kill()
                            child.wait()
                    raise

    code = 1
    try:
        if os.name != "nt" and not sys.platform.startswith("linux"):
            raise RuntimeError("Approved local acceptance requires native Windows or Linux")
        if dotnet is None:
            raise RuntimeError("dotnet executable not found; use the existing .NET 10 SDK")
        dotnet = str(Path(dotnet).resolve())
        env["CONFECTORY_DOTNET"] = dotnet
        code = run_stage("build", [dotnet, "build", "headless-core/LocalWebProbe", "-c", "Release", "--nologo"])
        if code:
            raise RuntimeError(f"Release build failed (exit {code})")
        print("Release build succeeded.", flush=True)
        command = [sys.executable, "-u", str(repo / "headless-core/probes/reconstruction_overlay.py"),
                   str(probe_evidence), "--approved"]
        if os.name != "nt":
            command = [sys.executable, "-u", str(repo / "tests/run_isolated_browser_test.py"), "--", *command]
        code = run_stage("acceptance", command)
        if code:
            raise RuntimeError(f"Approved acceptance failed (exit {code})")
        # Do not report success for an interrupted/incomplete test report.
        if not final_marker or status["performance_lines"] != 2 or not report.is_file():
            code = 1
            raise RuntimeError("Acceptance ended without the complete functional and performance evidence")
        with report.open(encoding="utf-8") as file:
            measurements = json.load(file)
        if not isinstance(measurements, dict) or set(measurements.get("summary", {})) != {"15", "405"}:
            code = 1
            raise RuntimeError("Expected the 15- and 405-object performance summaries")
        status["success"] = True
        status["phase"] = "complete"
        code = 0
    except KeyboardInterrupt:
        code = 130
        status["error"] = "Interrupted"
    except (OSError, RuntimeError, ValueError) as error:
        code = code or 1
        status["error"] = str(error)
    finally:
        status["elapsed_seconds"] = round(time.monotonic() - started, 1)
        status["exit_code"] = code
        (evidence / "status.json").write_text(json.dumps(status, indent=2), encoding="utf-8")
        if status["success"]:
            print(f"COMPLETE: {status['passes']} PASS lines, {status['performance_lines']} PERF lines; "
                  f"{status['elapsed_seconds']} s including build.", flush=True)
            print(f"Performance report: {report}", flush=True)
        else:
            print(f"FAIL: {status['phase']}: {status.get('error', 'Unknown failure')} (exit {code})", file=sys.stderr, flush=True)
        print(f"Evidence retained at: {evidence}", flush=True)
    return 0 if status["success"] else (code if 0 < code < 256 else 1)


if __name__ == "__main__":
    sys.exit(main())
