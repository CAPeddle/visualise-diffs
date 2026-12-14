#!/usr/bin/env python3
"""Run a long job detached from the calling session and read its outcome later, from any session.

Usage:
    python scripts/job-runner.py submit --cwd . --label suite -- dotnet test vdiff.sln -c Release
    python scripts/job-runner.py submit --env VDIFF_REFPACK_CACHE --json -- dotnet test vdiff.sln -c Release
    python scripts/job-runner.py status 20261212-2105-a3f9 [--json]
    python scripts/job-runner.py wait 20261212-2105-a3f9 [--max-secs 90]
    python scripts/job-runner.py log 20261212-2105-a3f9 [--tail 50]
    python scripts/job-runner.py cancel 20261212-2105-a3f9
    python scripts/job-runner.py list [--cwd DIR]

`submit` records the job, starts scripts/_job_supervisor.py through the operating system (on
Windows through WMI, so the supervisor is not a child of the calling process), and returns once the
supervisor has acknowledged, or after 15 s with a launch failure. The supervisor runs the command
after `--` with a clean environment (the user's default one plus each `--env NAME` copied from the
caller), writes combined stdout and stderr to out.log, and records one terminal state. Only one job
per working tree (the git top level of --cwd, else --cwd itself) may run at a time.

The values of the `--env` variables go to env.json, which the supervisor deletes once it has read
them (and `submit` deletes when the launch fails); meta.json keeps only their names.

Terminal states: succeeded, failed (non-zero exit or the command would not start), cancelled,
died (the supervisor vanished without recording an outcome; derived on each read, never stored),
launch-failed. `launching` and `running` are not terminal.

Exit codes:
    submit   0 started (prints the job id, or a JSON object with --json), 4 refused because the tree
             already has a running job (names it), 5 launch-failed, 2 usage error (no command after
             `--`, or --cwd is not a directory; nothing is claimed)
    status, log, cancel   0, or 3 for an unknown job id
    wait     0 the job is terminal, 2 still running after --max-secs (default 90, at most 170),
             3 unknown job id. The exit code never reports the job's own outcome; read `status`.
    list     0

State lives under AGENT_JOBS_HOME, else %LOCALAPPDATA%\\agent-jobs (Windows),
~/Library/Application Support/agent-jobs (macOS), ~/.local/share/agent-jobs (Linux), in
jobs/<id>/ (meta.json, env.json, ack.json, job.json, out.log, cancel-requested, terminal.json) and
locks/.
terminal.json is the completion file: it appears once, when the job reaches a recorded outcome.

Nothing is deleted automatically; remove old job folders by hand.

Ported from the author's shared tooling, 2026-12-14.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import secrets
import shutil
import signal
import subprocess
import sys
import time
from datetime import datetime, timezone
from pathlib import Path

import _job_supervisor as sup

ACK_TIMEOUT_SECS = 15.0
LAUNCH_TIMEOUT_SECS = 60.0
LAUNCHING_GRACE_SECS = 10.0
WAIT_DEFAULT_SECS = 90.0
WAIT_CAP_SECS = 170.0
STOP_CONFIRM_SECS = 5.0
ACTIVE_STATES = ("launching", "running")

EXIT_RUNNING = 2
EXIT_UNKNOWN = 3
EXIT_REFUSED = 4
EXIT_LAUNCH_FAILED = 5


def default_home() -> Path:
    if sys.platform == "darwin":
        return Path.home() / "Library" / "Application Support" / "agent-jobs"
    if sys.platform == "win32":
        return Path(os.environ["LOCALAPPDATA"]) / "agent-jobs"
    return Path.home() / ".local" / "share" / "agent-jobs"


def state_root() -> Path:
    return Path(os.path.abspath(os.environ.get("AGENT_JOBS_HOME") or default_home()))


def tree_of(cwd) -> str:
    path = os.path.realpath(cwd)
    try:
        top = subprocess.run(["git", "rev-parse", "--show-toplevel"], cwd=path, capture_output=True, text=True,
                             timeout=30)
        if top.returncode == 0 and top.stdout.strip():
            path = os.path.realpath(top.stdout.strip())
    except (OSError, subprocess.TimeoutExpired):
        pass
    return os.path.normcase(path)


def lock_path(root, tree) -> Path:
    return Path(root) / "locks" / (hashlib.sha256(tree.encode("utf-8")).hexdigest() + ".lock")


def job_dir_for(root, job_id) -> Path | None:
    if not job_id or job_id in (".", "..") or any(c in job_id for c in "/\\"):
        return None
    return Path(root) / "jobs" / job_id


def _age_secs(created) -> float:
    try:
        return (datetime.now(timezone.utc) - datetime.fromisoformat(created)).total_seconds()
    except (TypeError, ValueError):
        return float("inf")


def job_view(job_dir):
    job_dir = Path(job_dir)
    meta = sup.read_json(job_dir / "meta.json")
    if meta is None:
        return None
    view = {k: v for k, v in meta.items() if k != "env"}
    view["env"] = sorted(meta.get("env") or {})
    ack = sup.read_json(job_dir / "ack.json")
    job = sup.read_json(job_dir / "job.json")
    view.update(job_dir=str(job_dir), log=str(job_dir / "out.log"), terminal=str(job_dir / "terminal.json"),
                supervisor_pid=ack.get("pid") if ack else None, job_pid=job.get("pid") if job else None,
                exit_code=None, started=None, ended=None, detail="")
    term = sup.read_json(job_dir / "terminal.json")
    if term is None:
        if ack is None:
            within_ack_window = (_age_secs(meta.get("created"))
                                 <= LAUNCH_TIMEOUT_SECS + ACK_TIMEOUT_SECS + LAUNCHING_GRACE_SECS)
            state = "launching" if within_ack_window else None
        else:
            state = "running" if sup.process_alive(ack.get("pid"), ack.get("created")) else None
        if state is None:
            # The supervisor writes terminal.json just before it exits, so look once more.
            term = sup.read_json(job_dir / "terminal.json")
            state = "cancelled" if (job_dir / "cancel-requested").exists() else "died"
        if term is None:
            view["state"] = state
            return view
    view.update({k: term.get(k, view[k]) for k in ("exit_code", "started", "ended", "detail")})
    view["state"] = term.get("state", "died")
    return view


def status_line(view) -> str:
    code = "-" if view["exit_code"] is None else view["exit_code"]
    return f"{view['id']} {view['state']} exit={code} label={view.get('label') or '-'} cwd={view['cwd']}"


def effective_wait_secs(requested) -> float:
    return WAIT_DEFAULT_SECS if requested is None else max(0.0, min(float(requested), WAIT_CAP_SECS))


def wait_for_ack(job_dir, timeout):
    end = time.monotonic() + timeout
    while True:
        ack = sup.read_json(Path(job_dir) / "ack.json")
        if ack is not None or time.monotonic() >= end:
            return ack
        time.sleep(0.1)


def stop_job(job_dir) -> bool:
    """Kill the supervisor and, on POSIX, the job's process group; False if the job outlives the kill."""
    job_dir = Path(job_dir)
    ack = sup.read_json(job_dir / "ack.json")
    if ack:
        sup.terminate_process(ack.get("pid"), ack.get("created"))
    job = sup.read_json(job_dir / "job.json")
    sup.discard(job_dir / "env.json")
    if not job or sup.WINDOWS or not sup.process_alive(job.get("pid"), job.get("created")):
        return True
    try:
        os.killpg(job["pid"], signal.SIGKILL)
    except OSError:
        pass
    end = time.monotonic() + STOP_CONFIRM_SECS
    while sup.process_alive(job.get("pid"), job.get("created")):
        if time.monotonic() >= end:
            return False
        time.sleep(0.1)
    return True


def give_up(job_dir, state, detail) -> bool:
    won = sup.record_terminal(job_dir, state, detail=detail)
    stop_job(job_dir)
    sup.release_job_lock(job_dir)
    return won


def claim_job_dir(root):
    jobs = Path(root) / "jobs"
    jobs.mkdir(parents=True, exist_ok=True)
    while True:
        job_id = datetime.now().strftime("%Y%m%d-%H%M") + "-" + secrets.token_hex(2)
        try:
            (jobs / job_id).mkdir()
        except FileExistsError:
            continue
        return job_id, jobs / job_id


def claim_lock(root, lock, job_id, tree):
    lock.parent.mkdir(parents=True, exist_ok=True)
    for _ in range(5):
        if sup.create_exclusive_json(lock, {"job": job_id, "tree": tree}):
            return None
        with sup.lock_guard(lock):
            held = sup.read_json(lock)
            if held is None:
                # Gone (released after our create failed) or briefly unreadable: never remove it unseen.
                time.sleep(0.1)
                continue
            holder_dir = job_dir_for(root, held.get("job"))
            view = job_view(holder_dir) if holder_dir else None
            if view and view["state"] in ACTIVE_STATES:
                return view["id"], view["state"]
            if view and not stop_job(holder_dir):
                return view["id"], f"{view['state']}, its job still running"
            sup.discard(lock)
    return "unknown", "busy"


def resolve_command(command):
    found = shutil.which(command[0])
    return [os.path.abspath(found) if found else command[0]] + list(command[1:])


def launch_supervisor(job_dir, meta):
    if not sup.WINDOWS:
        try:
            subprocess.Popen([meta["python"], meta["supervisor"], str(job_dir)], cwd=meta["cwd"], close_fds=True,
                             start_new_session=True, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                             stderr=subprocess.DEVNULL)
        except OSError as exc:
            return False, f"could not start the supervisor: {exc}"
        return True, ""
    pwsh = shutil.which("pwsh")
    if not pwsh:
        return False, "pwsh was not found on PATH"
    script = ("$ErrorActionPreference = 'Stop'; "
              "$startup = New-CimInstance -ClassName Win32_ProcessStartup -ClientOnly -Property @{ShowWindow=[uint16]0}; "
              "$r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{"
              "CommandLine=$env:JOBRUNNER_COMMAND_LINE; CurrentDirectory=$env:JOBRUNNER_CWD; "
              "ProcessStartupInformation=$startup}; "
              "[pscustomobject]@{ReturnValue=[int]$r.ReturnValue; ProcessId=[int]$r.ProcessId} | ConvertTo-Json -Compress")
    env = dict(os.environ, JOBRUNNER_CWD=meta["cwd"],
               JOBRUNNER_COMMAND_LINE=f'"{meta["python"]}" "{meta["supervisor"]}" "{job_dir}"')
    try:
        done = subprocess.run([pwsh, "-NoProfile", "-NonInteractive", "-Command", script], env=env, text=True,
                              capture_output=True, stdin=subprocess.DEVNULL, timeout=LAUNCH_TIMEOUT_SECS)
    except (OSError, subprocess.TimeoutExpired) as exc:
        return False, f"could not run pwsh: {exc}"
    if done.returncode != 0:
        return False, f"pwsh exited {done.returncode}: {done.stderr.strip()}"
    try:
        created = json.loads(done.stdout.strip().splitlines()[-1])
    except (ValueError, IndexError):
        return False, f"unreadable launcher output: {done.stdout.strip()} {done.stderr.strip()}"
    if created.get("ReturnValue") != 0:
        return False, f"Win32_Process.Create returned {created.get('ReturnValue')}"
    return True, f"Win32_Process.Create ReturnValue=0 ProcessId={created.get('ProcessId')} {done.stderr.strip()}".strip()


def cmd_submit(args, launcher, ack_timeout) -> int:
    root = state_root()
    cwd = os.path.realpath(args.cwd or os.getcwd())
    tree = tree_of(cwd)
    lock = lock_path(root, tree)
    job_id, job_dir = claim_job_dir(root)
    env = {name: os.environ[name] for name in args.env or [] if name in os.environ}
    meta = {"id": job_id, "argv": resolve_command(args.command), "cwd": cwd, "tree": tree, "lock": str(lock),
            "label": args.label, "env": sorted(env), "supervisor": str(Path(sup.__file__).resolve()),
            "python": os.path.realpath(sys.executable), "created": sup.now_iso()}
    sup.write_json_atomic(job_dir / "meta.json", meta)
    holder = claim_lock(root, lock, job_id, tree)
    if holder:
        shutil.rmtree(job_dir, ignore_errors=True)
        text = f"refused: {tree} already has job {holder[0]} ({holder[1]}); wait for it or cancel it"
        print(json.dumps({"refused": True, "holder": holder[0], "state": holder[1]}) if args.json else text,
              file=sys.stdout if args.json else sys.stderr)
        return EXIT_REFUSED
    if env:
        sup.write_json_atomic(job_dir / "env.json", env, mode=0o600)
    started, detail = (launcher or launch_supervisor)(job_dir, meta)
    timeout = ACK_TIMEOUT_SECS if ack_timeout is None else ack_timeout
    ack = wait_for_ack(job_dir, timeout) if started else None
    if ack is None:
        why = detail if not started else (f"no acknowledgement from the supervisor within {timeout:g} s"
                                          + (f": {detail}" if detail else ""))
        give_up(job_dir, "launch-failed", why)
        print(json.dumps({"id": job_id, "state": "launch-failed", "detail": why}) if args.json
              else f"launch-failed {job_id}: {why}", file=sys.stdout if args.json else sys.stderr)
        return EXIT_LAUNCH_FAILED
    if args.json:
        print(json.dumps({"id": job_id, "state": "running", "job_dir": str(job_dir), "log": str(job_dir / "out.log"),
                          "terminal": str(job_dir / "terminal.json")}))
    else:
        print(job_id)
    return 0


def _find(args):
    job_dir = job_dir_for(state_root(), args.id)
    view = job_view(job_dir) if job_dir else None
    if view is None:
        print(f"unknown job id {args.id}", file=sys.stderr)
    return view


def cmd_status(args) -> int:
    view = _find(args)
    if view is None:
        return EXIT_UNKNOWN
    print(json.dumps(view, indent=2) if args.json else status_line(view))
    return 0


def cmd_wait(args) -> int:
    deadline = time.monotonic() + effective_wait_secs(args.max_secs)
    while True:
        view = _find(args)
        if view is None:
            return EXIT_UNKNOWN
        if view["state"] not in ACTIVE_STATES:
            print(status_line(view))
            return 0
        remaining = deadline - time.monotonic()
        if remaining <= 0:
            print(status_line(view))
            return EXIT_RUNNING
        time.sleep(min(0.5, remaining))


def tail_text(path, lines) -> str:
    try:
        with open(path, "rb") as fh:
            pos = fh.seek(0, os.SEEK_END)
            data = b""
            while pos > 0 and data.count(b"\n") <= lines:
                step = min(65536, pos)
                pos -= step
                fh.seek(pos)
                data = fh.read(step) + data
    except OSError:
        return ""
    kept = data.splitlines(keepends=True)[-lines:] if lines > 0 else []
    return b"".join(kept).decode("utf-8", errors="replace")


def cmd_log(args) -> int:
    view = _find(args)
    if view is None:
        return EXIT_UNKNOWN
    sys.stdout.write(tail_text(view["log"], args.tail))
    return 0


def cmd_cancel(args) -> int:
    view = _find(args)
    if view is None:
        return EXIT_UNKNOWN
    job_dir = Path(view["job_dir"])
    if view["state"] not in ACTIVE_STATES:
        if view["state"] == "died":
            stop_job(job_dir)
        print(f"already {view['state']}: {status_line(view)}")
        return 0
    (job_dir / "cancel-requested").write_bytes(b"")
    stop_job(job_dir)
    give_up(job_dir, "cancelled", "cancel requested")
    print(status_line(job_view(job_dir)))
    return 0


def cmd_list(args) -> int:
    root = state_root()
    want = tree_of(args.cwd) if args.cwd else None
    jobs = root / "jobs"
    views = [job_view(job_dir) for job_dir in (jobs.iterdir() if jobs.is_dir() else [])]
    views = [v for v in views if v and (want is None or v.get("tree") == want)]
    for view in sorted(views, key=lambda v: (str(v.get("created")), v["id"]), reverse=True):
        print(f"{view['id']} {view['state']} {view.get('label') or '-'} {view['cwd']}")
    return 0


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description="Run long jobs detached from the calling session and read them later.")
    verbs = parser.add_subparsers(dest="verb", required=True)
    submit = verbs.add_parser("submit", help="start a job: submit [options] -- COMMAND [ARGS...]")
    submit.add_argument("--cwd", help="working directory for the job (default: the current directory)")
    submit.add_argument("--label", help="a short note shown by status and list")
    submit.add_argument("--env", action="append", metavar="NAME",
                        help="copy this variable from the caller into the job (repeatable); the job gets no others")
    submit.add_argument("--json", action="store_true", help="print a JSON object instead of just the job id")
    status = verbs.add_parser("status", help="print the state of one job")
    status.add_argument("id")
    status.add_argument("--json", action="store_true", help="print every recorded field")
    wait = verbs.add_parser("wait", help="wait for a job to reach a terminal state, for at most --max-secs")
    wait.add_argument("id")
    wait.add_argument("--max-secs", type=float, help=f"default {WAIT_DEFAULT_SECS:g}, at most {WAIT_CAP_SECS:g}")
    log = verbs.add_parser("log", help="print the end of a job's output")
    log.add_argument("id")
    log.add_argument("--tail", type=int, default=50, help="number of lines (default 50)")
    cancel = verbs.add_parser("cancel", help="stop a running job and its processes")
    cancel.add_argument("id")
    listing = verbs.add_parser("list", help="list jobs, newest first")
    listing.add_argument("--cwd", help="only jobs for the working tree of this directory")
    return parser


def main(argv=None, launcher=None, ack_timeout=None) -> int:
    argv = list(sys.argv[1:] if argv is None else argv)
    command = []
    if "--" in argv:
        split = argv.index("--")
        argv, command = argv[:split], argv[split + 1:]
    parser = build_parser()
    args = parser.parse_args(argv)
    if args.verb == "submit":
        if not command:
            parser.error("submit needs a command after `--`")
        if args.cwd and not os.path.isdir(args.cwd):
            parser.error(f"--cwd is not a directory: {args.cwd}")
        args.command = command
        return cmd_submit(args, launcher, ack_timeout)
    return {"status": cmd_status, "wait": cmd_wait, "log": cmd_log, "cancel": cmd_cancel,
            "list": cmd_list}[args.verb](args)


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main())
