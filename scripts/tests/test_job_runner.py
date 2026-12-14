"""Tests for scripts/_job_supervisor.py and scripts/job-runner.py, the durable job runner.

Run from the repo root:  python -m unittest discover -s scripts/tests -p test_job_runner.py

Nothing here touches the real state root: every test points AGENT_JOBS_HOME at a temporary folder
and launches the supervisor through a fake launcher (a plain subprocess, nothing, or a late one).
The one real-launcher test is Windows only and uses a temporary, non-repository working directory.
"""
import contextlib
import importlib.util
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import textwrap
import threading
import time
import unittest
from datetime import datetime, timedelta, timezone
from pathlib import Path
from unittest import mock

HERE = Path(__file__).resolve().parent
SCRIPTS = HERE.parent
SUPERVISOR = SCRIPTS / "_job_supervisor.py"
RUNNER = SCRIPTS / "job-runner.py"
sys.path.insert(0, str(SCRIPTS))
import _job_supervisor as sup  # noqa: E402

SPEC = importlib.util.spec_from_file_location("job_runner_under_test", RUNNER)
jr = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(jr)

WINDOWS = sys.platform == "win32"
DEVNULL = subprocess.DEVNULL


def now_iso(delta=0):
    return (datetime.now(timezone.utc) + timedelta(seconds=delta)).isoformat(timespec="seconds")


def py(code):
    return [sys.executable, "-c", textwrap.dedent(code)]


def wait_until(predicate, timeout=20.0, step=0.05):
    end = time.monotonic() + timeout
    while time.monotonic() < end:
        value = predicate()
        if value:
            return value
        time.sleep(step)
    return predicate()


class SubprocessLauncher:
    """Runs the supervisor as a plain subprocess, as the real launcher does but without WMI."""

    def __init__(self):
        self.procs, self.job_dirs = [], []

    def __call__(self, job_dir, meta):
        self.procs.append(subprocess.Popen([sys.executable, str(SUPERVISOR), str(job_dir)], cwd=meta["cwd"],
                                           stdin=DEVNULL, stdout=DEVNULL, stderr=DEVNULL))
        self.job_dirs.append(Path(job_dir))
        return True, ""


class StartsNothing:
    def __init__(self, ok=True, detail=""):
        self.ok, self.detail, self.calls = ok, detail, []

    def __call__(self, job_dir, meta):
        self.calls.append(Path(job_dir))
        return self.ok, self.detail


class JobRunnerCase(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory(prefix="jobrunner-test-")
        self.base = Path(self._tmp.name).resolve()
        self.root = self.base / "state"
        self.work = self.base / "work"
        self.work.mkdir()
        patcher = mock.patch.dict(os.environ, {"AGENT_JOBS_HOME": str(self.root),
                                               "GIT_CEILING_DIRECTORIES": str(self.base)})
        patcher.start()
        self.addCleanup(patcher.stop)
        self.addCleanup(self._tmp.cleanup)
        self.addCleanup(self.stop_all_jobs)
        self.launcher = SubprocessLauncher()

    def stop_all_jobs(self):
        """Kill every supervisor and job the test started, and wait until they are gone, so Windows
        will let the temporary folder (the job's working directory) be deleted."""
        for proc, job_dir in zip(self.launcher.procs, self.launcher.job_dirs):
            wait_until(lambda: proc.poll() is not None or (job_dir / "job.json").exists()
                       or (job_dir / "terminal.json").exists(), timeout=15)
        job_dirs = list((self.root / "jobs").glob("*"))
        for job_dir in job_dirs:
            ack = sup.read_json(job_dir / "ack.json") or {}
            if ack.get("pid") != os.getpid():
                jr.stop_job(job_dir)
        for proc in self.launcher.procs + getattr(self, "extra_procs", []):
            if proc.poll() is None:
                proc.kill()
            proc.wait()
        for job_dir in job_dirs:
            job = sup.read_json(job_dir / "job.json")
            if job:
                wait_until(lambda: not sup.process_alive(job["pid"], job["created"]), timeout=15)

    def run_cli(self, *argv, launcher=None, ack_timeout=None):
        out, err = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            try:
                rc = jr.main(list(argv), launcher=launcher or self.launcher, ack_timeout=ack_timeout)
            except SystemExit as exc:
                rc = exc.code
        return rc, out.getvalue(), err.getvalue()

    def make_job(self, job_id="20261212-2100-aaaa", argv=None, cwd=None, env=None, label="fixture", created=None):
        cwd = str(cwd or self.work)
        job_dir = self.root / "jobs" / job_id
        job_dir.mkdir(parents=True)
        tree = jr.tree_of(cwd)
        meta = {"id": job_id, "argv": argv or [sys.executable, "-c", "pass"], "cwd": cwd, "tree": tree,
                "lock": str(jr.lock_path(self.root, tree)), "label": label, "env": sorted(env or {}),
                "supervisor": str(SUPERVISOR), "python": sys.executable, "created": created or now_iso()}
        sup.write_json_atomic(job_dir / "meta.json", meta)
        if env:
            sup.write_json_atomic(job_dir / "env.json", env)
        return job_dir

    def run_supervisor(self, job_dir):
        return subprocess.run([sys.executable, str(SUPERVISOR), str(job_dir)], stdin=DEVNULL, stdout=DEVNULL,
                              stderr=DEVNULL, timeout=60)

    def terminal(self, job_dir):
        return json.loads((Path(job_dir) / "terminal.json").read_text(encoding="utf-8"))

    def log(self, job_dir):
        return (Path(job_dir) / "out.log").read_text(encoding="utf-8")

    def mark_supervisor_running(self, job_dir):
        """The test process stands in for a live supervisor: its own pid and creation time."""
        pid = os.getpid()
        sup.write_json_atomic(job_dir / "ack.json", {"pid": pid, "created": sup.process_identity(pid), "time": now_iso()})

    def mark_supervisor_dead(self, job_dir):
        child = subprocess.Popen([sys.executable, "-c", "pass"])
        identity = sup.process_identity(child.pid) or "gone"
        child.wait()
        sup.write_json_atomic(job_dir / "ack.json", {"pid": child.pid, "created": identity, "time": now_iso()})

    def stale_lock_held_by(self, job_dir):
        tree = jr.tree_of(str(self.work))
        lock = jr.lock_path(self.root, tree)
        lock.parent.mkdir(parents=True, exist_ok=True)
        sup.create_exclusive_json(lock, {"job": job_dir.name, "tree": tree})
        return lock, tree

    def make_repo(self, name):
        repo = self.base / name
        repo.mkdir()
        subprocess.run(["git", "init", "-q"], cwd=repo, check=True)
        return repo


class SupervisorTest(JobRunnerCase):
    def test_job_printing_three_lines_ends_succeeded_with_all_lines_in_the_log(self):
        job = self.make_job(argv=py("print('one'); print('two'); print('three')"))
        self.run_supervisor(job)
        term = self.terminal(job)
        self.assertEqual((term["state"], term["exit_code"]), ("succeeded", 0))
        self.assertTrue(term["started"] and term["ended"])
        self.assertEqual(self.log(job).split(), ["one", "two", "three"])
        self.assertTrue((job / "ack.json").exists())

    def test_job_exiting_3_ends_failed_with_exit_code_3(self):
        job = self.make_job(argv=py("import sys; sys.exit(3)"))
        self.run_supervisor(job)
        term = self.terminal(job)
        self.assertEqual((term["state"], term["exit_code"]), ("failed", 3))

    def test_missing_executable_ends_failed_with_the_start_error_in_the_log(self):
        missing = str(self.base / "no-such-program.exe")
        job = self.make_job(argv=[missing])
        self.run_supervisor(job)
        term = self.terminal(job)
        self.assertEqual(term["state"], "failed")
        self.assertIsNone(term["exit_code"])
        self.assertIn("no-such-program", self.log(job))
        self.assertIn("no-such-program", term["detail"])

    def test_terminal_file_written_by_someone_else_while_the_job_runs_is_not_overwritten(self):
        sentinel = self.base / "release"
        job = self.make_job(argv=py("""
            import os, sys, time
            while not os.path.exists(sys.argv[1]):
                time.sleep(0.05)
        """) + [str(sentinel)])
        proc = subprocess.Popen([sys.executable, str(SUPERVISOR), str(job)], stdin=DEVNULL, stdout=DEVNULL, stderr=DEVNULL)
        self.launcher.procs.append(proc)
        self.assertTrue(wait_until(lambda: (job / "job.json").exists()))
        self.assertTrue(sup.write_terminal(job, "cancelled", detail="first"))
        sentinel.write_text("go")
        proc.wait(30)
        term = self.terminal(job)
        self.assertEqual((term["state"], term["detail"]), ("cancelled", "first"))
        self.assertFalse(sup.write_terminal(job, "succeeded", exit_code=0))

    def test_supervisor_started_after_a_terminal_file_acks_and_does_not_start_the_job(self):
        marker = self.base / "job-ran"
        job = self.make_job(argv=py("import sys; open(sys.argv[1], 'w').close()") + [str(marker)])
        sup.create_exclusive_json(job / "terminal.json", {"state": "launch-failed", "exit_code": None,
                                                           "started": None, "ended": now_iso(), "detail": "gave up"})
        self.run_supervisor(job)
        self.assertTrue((job / "ack.json").exists())
        self.assertFalse(marker.exists())
        self.assertFalse((job / "job.json").exists())
        self.assertEqual(self.terminal(job)["state"], "launch-failed")

    def test_invalid_utf8_from_the_job_still_gives_a_readable_log(self):
        job = self.make_job(argv=py("""
            import sys
            sys.stdout.buffer.write(b'before \\xff\\xfe after\\n')
            sys.stdout.flush()
        """))
        self.run_supervisor(job)
        text = self.log(job)
        self.assertIn("before", text)
        self.assertIn("after", text)
        self.assertEqual(self.terminal(job)["state"], "succeeded")

    def test_job_sees_only_allowlisted_variables_plus_the_two_python_ones(self):
        job = self.make_job(argv=py("import json, os; print(json.dumps(dict(os.environ)))"),
                            env={"JOBTEST_ALLOWED": "kept"})
        with mock.patch.dict(os.environ, {"JOBTEST_SECRET": "leaked"}):
            self.run_supervisor(job)
        seen = json.loads(self.log(job).strip().splitlines()[-1])
        self.assertEqual(seen.get("JOBTEST_ALLOWED"), "kept")
        self.assertEqual(seen.get("PYTHONUNBUFFERED"), "1")
        self.assertEqual(seen.get("PYTHONUTF8"), "1")
        self.assertNotIn("JOBTEST_SECRET", seen)
        self.assertNotIn("AGENT_JOBS_HOME", seen)
        self.assertFalse((job / "env.json").exists())

    def test_output_the_job_writes_to_stderr_reaches_the_log(self):
        job = self.make_job(argv=py("import sys; sys.stderr.write('to-stderr\\n'); sys.stderr.flush()"))
        self.run_supervisor(job)
        self.assertIn("to-stderr", self.log(job))

    def test_a_listed_variable_with_no_value_in_env_json_fails_the_job_without_running_it(self):
        marker = self.base / "job-ran"
        job = self.make_job(argv=py("import sys; open(sys.argv[1], 'w').close()") + [str(marker)],
                            env={"JOBTEST_ALLOWED": "kept"})
        (job / "env.json").unlink()
        self.run_supervisor(job)
        term = self.terminal(job)
        self.assertEqual(term["state"], "failed")
        self.assertIn("JOBTEST_ALLOWED", term["detail"])
        self.assertFalse(marker.exists())

    @unittest.skipUnless(WINDOWS, "Job Objects are a Windows mechanism")
    def test_killing_the_supervisor_ends_the_whole_tree_including_a_reparented_grandchild(self):
        pid_file = self.base / "grandchild.pid"
        grandchild = self.base / "grandchild.py"
        grandchild.write_text("import os, sys, time\nopen(sys.argv[1], 'w').write(str(os.getpid()))\ntime.sleep(120)\n")
        middle = self.base / "middle.py"
        middle.write_text("import subprocess, sys\nsubprocess.Popen([sys.executable, sys.argv[1], sys.argv[2]])\n")
        root_job = self.base / "root.py"
        root_job.write_text("import subprocess, sys, time\n"
                            "subprocess.run([sys.executable, sys.argv[1], sys.argv[2], sys.argv[3]])\n"
                            "time.sleep(120)\n")
        job = self.make_job(argv=[sys.executable, str(root_job), str(middle), str(grandchild), str(pid_file)])
        proc = subprocess.Popen([sys.executable, str(SUPERVISOR), str(job)], stdin=DEVNULL, stdout=DEVNULL, stderr=DEVNULL)
        self.launcher.procs.append(proc)
        self.assertTrue(wait_until(lambda: pid_file.exists() and pid_file.read_text() and (job / "job.json").exists()))
        grandchild_pid = int(pid_file.read_text())
        grandchild_identity = sup.process_identity(grandchild_pid)
        self.assertIsNotNone(grandchild_identity)
        job_info = sup.read_json(job / "job.json")
        ack = sup.read_json(job / "ack.json")
        self.assertTrue(sup.terminate_process(ack["pid"], ack["created"]))
        self.assertTrue(wait_until(lambda: not sup.process_alive(grandchild_pid, grandchild_identity), timeout=15))
        self.assertTrue(wait_until(lambda: not sup.process_alive(job_info["pid"], job_info["created"]), timeout=15))


class ReadSideTest(JobRunnerCase):
    def finished_job(self, **kw):
        job = self.make_job(**kw)
        sup.create_exclusive_json(job / "terminal.json", {"state": "failed", "exit_code": 7, "started": now_iso(-5),
                                                           "ended": now_iso(), "detail": "boom"})
        (job / "out.log").write_text("line1\nline2\nline3\n", encoding="utf-8")
        return job

    def test_status_of_a_finished_job_prints_state_and_exit_code(self):
        job = self.finished_job()
        rc, out, _ = self.run_cli("status", job.name)
        self.assertEqual(rc, 0)
        for part in (job.name, "failed", "7", "fixture", str(self.work)):
            self.assertIn(part, out)
        self.assertEqual(len(out.strip().splitlines()), 1)

    def test_status_json_round_trips_every_recorded_field(self):
        job = self.finished_job(env={"TOKEN": "hunter2"})
        rc, out, _ = self.run_cli("status", job.name, "--json")
        self.assertEqual(rc, 0)
        view = json.loads(out)
        meta = json.loads((job / "meta.json").read_text(encoding="utf-8"))
        for key, value in meta.items():
            if key == "env":
                self.assertEqual(view["env"], ["TOKEN"])
            else:
                self.assertEqual(view[key], value, key)
        term = self.terminal(job)
        for key, value in term.items():
            self.assertEqual(view[key], value, key)
        self.assertNotIn("hunter2", out)

    def test_status_of_an_unknown_id_exits_3(self):
        self.assertEqual(self.run_cli("status", "20261212-0000-ffff")[0], 3)
        self.assertEqual(self.run_cli("log", "20261212-0000-ffff")[0], 3)
        self.assertEqual(self.run_cli("cancel", "20261212-0000-ffff")[0], 3)

    def test_wait_returns_2_on_a_running_job_and_0_on_a_terminal_one(self):
        running = self.make_job("20261212-2100-aaaa")
        self.mark_supervisor_running(running)
        started = time.monotonic()
        self.assertEqual(self.run_cli("wait", running.name, "--max-secs", "1")[0], 2)
        self.assertGreaterEqual(time.monotonic() - started, 0.9)
        done = self.finished_job(job_id="20261212-2100-bbbb")
        started = time.monotonic()
        self.assertEqual(self.run_cli("wait", done.name, "--max-secs", "30")[0], 0)
        self.assertLess(time.monotonic() - started, 5)
        self.assertEqual(self.run_cli("wait", "20261212-0000-ffff", "--max-secs", "30")[0], 3)

    def test_wait_defaults_to_90_seconds_and_is_capped_at_170(self):
        running = self.make_job()
        self.mark_supervisor_running(running)

        class Clock:
            now = 0.0

            def monotonic(self):
                return self.now

            def sleep(self, secs):
                self.now += secs

            time = staticmethod(time.time)

        for extra, expected in (([], 90), (["--max-secs", "9999"], 170), (["--max-secs", "5"], 5)):
            clock = Clock()
            with mock.patch.object(jr, "time", clock):
                rc = self.run_cli("wait", running.name, *extra)[0]
            self.assertEqual(rc, 2)
            self.assertAlmostEqual(clock.now, expected, delta=1.5)

    def test_supervisor_pid_alive_with_a_different_creation_time_reads_died(self):
        job = self.make_job()
        sup.write_json_atomic(job / "ack.json", {"pid": os.getpid(), "created": "1", "time": now_iso()})
        rc, out, _ = self.run_cli("status", job.name, "--json")
        self.assertEqual(json.loads(out)["state"], "died")

    def test_dead_supervisor_without_a_terminal_file_reads_died_and_writes_nothing(self):
        job = self.make_job()
        self.mark_supervisor_dead(job)
        before = sorted(p.name for p in job.iterdir())
        rc, out, _ = self.run_cli("status", job.name, "--json")
        self.assertEqual(json.loads(out)["state"], "died")
        self.assertEqual(self.run_cli("wait", job.name, "--max-secs", "1")[0], 0)
        self.run_cli("log", job.name)
        self.assertEqual(sorted(p.name for p in job.iterdir()), before)

    def test_dead_supervisor_with_a_cancel_marker_reads_cancelled(self):
        job = self.make_job()
        self.mark_supervisor_dead(job)
        (job / "cancel-requested").write_text("")
        rc, out, _ = self.run_cli("status", job.name, "--json")
        self.assertEqual(json.loads(out)["state"], "cancelled")

    def test_a_job_with_no_acknowledgement_is_launching_until_the_ack_window_has_passed(self):
        fresh = self.make_job("20261212-2100-aaaa")
        stale = self.make_job("20261212-2100-bbbb", created=now_iso(-600))
        self.assertEqual(json.loads(self.run_cli("status", fresh.name, "--json")[1])["state"], "launching")
        self.assertEqual(json.loads(self.run_cli("status", stale.name, "--json")[1])["state"], "died")

    def test_log_prints_the_last_n_lines(self):
        job = self.finished_job()
        rc, out, _ = self.run_cli("log", job.name, "--tail", "2")
        self.assertEqual((rc, out.split()), (0, ["line2", "line3"]))
        rc, out, _ = self.run_cli("log", job.name, "--tail", "50")
        self.assertEqual(out.split(), ["line1", "line2", "line3"])

    def test_list_shows_newest_first_with_state_and_label(self):
        older = self.finished_job(job_id="20261212-1000-ffff", label="older-one", created=now_iso(-120))
        newer = self.make_job("20261212-1000-aaaa", label="newer-one", created=now_iso(-60))
        self.mark_supervisor_running(newer)
        rc, out, _ = self.run_cli("list")
        lines = out.strip().splitlines()
        self.assertEqual(rc, 0)
        self.assertEqual(len(lines), 2)
        self.assertIn("newer-one", lines[0])
        self.assertIn("running", lines[0])
        self.assertIn("older-one", lines[1])
        self.assertIn("failed", lines[1])

    def test_list_cwd_shows_only_the_jobs_of_that_tree(self):
        other = self.base / "other"
        other.mkdir()
        mine = self.make_job("20261212-1000-aaaa", label="mine")
        self.make_job("20261212-1100-bbbb", cwd=other, label="theirs")
        rc, out, _ = self.run_cli("list", "--cwd", str(self.work))
        self.assertIn("mine", out)
        self.assertNotIn("theirs", out)

    @unittest.skipUnless(WINDOWS, "path case is only ignored on Windows")
    def test_list_cwd_matches_case_insensitively_on_windows(self):
        self.make_job("20261212-1000-aaaa", label="mine")
        rc, out, _ = self.run_cli("list", "--cwd", str(self.work).upper())
        self.assertIn("mine", out)

    def test_truncated_meta_makes_that_job_unknown_and_list_still_prints_the_others(self):
        broken = self.make_job("20261212-1000-aaaa", label="broken")
        (broken / "meta.json").write_text('{"id": "20261212-1000-aaaa", "argv": [', encoding="utf-8")
        self.make_job("20261212-1100-bbbb", label="healthy")
        self.assertEqual(self.run_cli("status", broken.name)[0], 3)
        rc, out, _ = self.run_cli("list")
        self.assertEqual(rc, 0)
        self.assertIn("healthy", out)
        self.assertNotIn("broken", out)

    def test_a_truncated_terminal_file_reads_as_missing(self):
        job = self.make_job()
        self.mark_supervisor_running(job)
        (job / "terminal.json").write_text('{"state": "succ', encoding="utf-8")
        self.assertEqual(json.loads(self.run_cli("status", job.name, "--json")[1])["state"], "running")


class TreeKeyTest(JobRunnerCase):
    @unittest.skipUnless(WINDOWS, "path case is only ignored on Windows")
    def test_paths_differing_only_in_case_share_one_lock_on_windows(self):
        self.assertEqual(jr.lock_path(self.root, jr.tree_of(str(self.work))),
                         jr.lock_path(self.root, jr.tree_of(str(self.work).upper())))

    def test_subdirectory_maps_to_its_repository_and_a_worktree_is_its_own_tree(self):
        repo = self.make_repo("repo")
        (repo / "sub").mkdir()
        subprocess.run(["git", "worktree", "add", "--orphan", "-b", "wt1", str(self.base / "wt")], cwd=repo,
                       check=True, stdout=DEVNULL, stderr=DEVNULL)
        self.assertEqual(jr.tree_of(str(repo / "sub")), jr.tree_of(str(repo)))
        self.assertNotEqual(jr.tree_of(str(self.base / "wt")), jr.tree_of(str(repo)))
        self.assertNotEqual(jr.lock_path(self.root, jr.tree_of(str(self.base / "wt"))),
                            jr.lock_path(self.root, jr.tree_of(str(repo))))


class SubmitCancelTest(JobRunnerCase):
    SLEEPER = py("import time; time.sleep(60)")

    def submit(self, *command, cwd=None, extra=(), **kw):
        return self.run_cli("submit", "--cwd", str(cwd or self.work), *extra, "--", *command, **kw)

    def state_of(self, job_id):
        return json.loads(self.run_cli("status", job_id, "--json")[1])["state"]

    def test_submit_returns_an_id_and_the_job_reaches_succeeded(self):
        rc, out, _ = self.submit(*py("print('hello')"), extra=["--label", "greeting"])
        self.assertEqual(rc, 0)
        job_id = out.strip()
        self.assertRegex(job_id, r"^\d{8}-\d{4}-[0-9a-f]{4}$")
        self.assertEqual(self.run_cli("wait", job_id, "--max-secs", "60")[0], 0)
        view = json.loads(self.run_cli("status", job_id, "--json")[1])
        self.assertEqual((view["state"], view["exit_code"], view["label"]), ("succeeded", 0, "greeting"))
        self.assertIn("hello", self.run_cli("log", job_id)[1])
        self.assertFalse(any((self.root / "locks").glob("*.lock")))

    def test_submit_json_prints_the_id_and_the_completion_file_path(self):
        rc, out, _ = self.submit(*py("pass"), extra=["--json"])
        info = json.loads(out)
        self.assertEqual(rc, 0)
        self.assertTrue(info["terminal"].endswith("terminal.json"))
        self.assertEqual(info["id"], Path(info["job_dir"]).name)

    def test_submit_resolves_the_executable_and_copies_only_allowlisted_variables(self):
        show = "import os; print(os.environ.get('JOBTEST_ALLOWED'), os.environ.get('JOBTEST_OTHER'))"
        with mock.patch.dict(os.environ, {"JOBTEST_ALLOWED": "value-7f3a", "JOBTEST_OTHER": "no"}):
            rc, out, _ = self.submit("python", "-c", show, extra=["--env", "JOBTEST_ALLOWED", "--env", "JOBTEST_MISSING"])
        job_id = out.strip()
        self.assertEqual(self.run_cli("wait", job_id, "--max-secs", "60")[0], 0)
        job_dir = self.root / "jobs" / job_id
        meta = json.loads((job_dir / "meta.json").read_text(encoding="utf-8"))
        self.assertTrue(os.path.isabs(meta["argv"][0]))
        self.assertEqual(meta["env"], ["JOBTEST_ALLOWED"])
        self.assertEqual(meta["supervisor"], str(SUPERVISOR))
        self.assertTrue(os.path.isabs(meta["python"]))
        self.assertEqual(self.log(job_dir).split(), ["value-7f3a", "None"])
        self.assertFalse((job_dir / "env.json").exists())
        for path in job_dir.iterdir():
            self.assertNotIn(b"value-7f3a", path.read_bytes() if path.name != "out.log" else b"", path.name)

    def test_a_launch_failure_deletes_the_env_values(self):
        nothing = StartsNothing()
        with mock.patch.dict(os.environ, {"JOBTEST_ALLOWED": "value-7f3a"}):
            rc, out, err = self.submit(*py("pass"), extra=["--env", "JOBTEST_ALLOWED"], launcher=nothing,
                                       ack_timeout=0.2)
        self.assertEqual(rc, 5)
        self.assertFalse((nothing.calls[0] / "env.json").exists())

    def test_second_submit_for_the_same_tree_is_refused_naming_the_first_job(self):
        rc, first, _ = self.submit(*self.SLEEPER)
        first = first.strip()
        rc, out, err = self.submit(*py("pass"))
        self.assertEqual(rc, 4)
        self.assertIn(first, out + err)
        self.assertEqual(len(list((self.root / "jobs").glob("*"))), 1)

    def test_submit_for_the_same_tree_after_the_first_ended_succeeds(self):
        rc, first, _ = self.submit(*py("pass"))
        self.assertEqual(self.run_cli("wait", first.strip(), "--max-secs", "60")[0], 0)
        rc, second, _ = self.submit(*py("pass"))
        self.assertEqual(rc, 0)
        self.assertNotEqual(first.strip(), second.strip())

    def test_a_lock_whose_holder_died_is_reclaimed_by_the_next_submit(self):
        dead = self.make_job("20261212-1000-dead")
        self.mark_supervisor_dead(dead)
        lock = jr.lock_path(self.root, jr.tree_of(str(self.work)))
        lock.parent.mkdir(parents=True, exist_ok=True)
        sup.create_exclusive_json(lock, {"job": dead.name, "tree": jr.tree_of(str(self.work))})
        rc, out, _ = self.submit(*self.SLEEPER)
        self.assertEqual(rc, 0)
        self.assertEqual(sup.read_json(lock)["job"], out.strip())

    def test_two_submits_reclaiming_one_stale_lock_cannot_both_win(self):
        dead = self.make_job("20261212-1000-dead")
        self.mark_supervisor_dead(dead)
        lock, tree = self.stale_lock_held_by(dead)
        first, second = self.make_job("20261212-1001-aaaa"), self.make_job("20261212-1001-bbbb")
        first_judging, second_done = threading.Event(), threading.Event()
        real_view = jr.job_view

        def view_that_pauses_the_first_claimer(job_dir):
            view = real_view(job_dir)
            if threading.current_thread().name == "first" and Path(job_dir).name == dead.name:
                first_judging.set()
                second_done.wait(2)
            return view

        results = {}

        def claim(job_dir):
            results[job_dir.name] = jr.claim_lock(self.root, lock, job_dir.name, tree)

        with mock.patch.object(jr, "job_view", view_that_pauses_the_first_claimer):
            a = threading.Thread(target=claim, args=(first,), name="first")
            a.start()
            self.assertTrue(first_judging.wait(10))
            b = threading.Thread(target=lambda: (claim(second), second_done.set()), name="second")
            b.start()
            a.join(30)
            b.join(30)
        winners = [name for name, holder in results.items() if holder is None]
        self.assertEqual(len(results), 2)
        self.assertEqual(len(winners), 1, results)
        self.assertEqual(sup.read_json(lock)["job"], winners[0])

    def test_a_lock_that_vanishes_after_a_failed_create_is_not_removed_unseen(self):
        lock, tree = self.stale_lock_held_by(self.make_job("20261212-1000-held"))
        other = self.make_job("20261212-1001-bbbb")
        mine = self.make_job("20261212-1001-aaaa")
        real_read = sup.read_json
        calls = {"n": 0}

        def read_after_a_release_and_another_create(path):
            if Path(path) == lock and calls["n"] == 0:
                calls["n"] += 1
                lock.unlink()
                result = real_read(path)
                sup.create_exclusive_json(lock, {"job": other.name, "tree": tree})
                return result
            return real_read(path)

        with mock.patch.object(jr.sup, "read_json", read_after_a_release_and_another_create):
            holder = jr.claim_lock(self.root, lock, mine.name, tree)
        self.assertEqual(holder, (other.name, "launching"))
        self.assertEqual(sup.read_json(lock)["job"], other.name)

    def _died_holder_with_a_live_job(self, killed):
        dead = self.make_job("20261212-1000-dead")
        self.mark_supervisor_dead(dead)
        fake_pid = 2 ** 30
        sup.write_json_atomic(dead / "job.json", {"pid": fake_pid, "created": "fake"})
        alive = {"job": True}
        kills = []

        def killpg(pid, sig):
            kills.append(pid)
            if killed:
                alive["job"] = False

        patches = [mock.patch.object(jr.sup, "WINDOWS", False),
                   mock.patch.object(jr.sup, "process_alive", lambda pid, ident: pid == fake_pid and alive["job"]),
                   mock.patch.object(jr.os, "killpg", killpg, create=True),
                   mock.patch.object(jr.signal, "SIGKILL", 9, create=True),
                   mock.patch.object(jr.sup, "lock_guard", contextlib.nullcontext),
                   mock.patch.object(jr, "STOP_CONFIRM_SECS", 0.3)]
        for patcher in patches:
            patcher.start()
            self.addCleanup(patcher.stop)
        return dead, kills

    def test_reclaiming_a_died_holder_first_kills_its_still_running_posix_job(self):
        dead, kills = self._died_holder_with_a_live_job(killed=True)
        lock, tree = self.stale_lock_held_by(dead)
        mine = self.make_job("20261212-1001-aaaa")
        self.assertIsNone(jr.claim_lock(self.root, lock, mine.name, tree))
        self.assertEqual(kills, [2 ** 30])
        self.assertEqual(sup.read_json(lock)["job"], mine.name)

    def test_a_died_holder_whose_posix_job_survives_the_kill_keeps_the_tree(self):
        dead, kills = self._died_holder_with_a_live_job(killed=False)
        lock, tree = self.stale_lock_held_by(dead)
        mine = self.make_job("20261212-1001-aaaa")
        holder = jr.claim_lock(self.root, lock, mine.name, tree)
        self.assertEqual(holder[0], dead.name)
        self.assertEqual(sup.read_json(lock)["job"], dead.name)

    def test_cancel_on_a_died_job_kills_its_still_running_posix_job(self):
        dead, kills = self._died_holder_with_a_live_job(killed=True)
        rc, out, _ = self.run_cli("cancel", dead.name)
        self.assertEqual(rc, 0)
        self.assertIn("already died", out)
        self.assertEqual(kills, [2 ** 30])

    def test_a_lock_whose_holder_is_terminal_is_reclaimed_by_the_next_submit(self):
        done = self.make_job("20261212-1000-done")
        sup.create_exclusive_json(done / "terminal.json", {"state": "succeeded", "exit_code": 0, "started": None,
                                                            "ended": now_iso(), "detail": ""})
        lock = jr.lock_path(self.root, jr.tree_of(str(self.work)))
        lock.parent.mkdir(parents=True, exist_ok=True)
        sup.create_exclusive_json(lock, {"job": done.name, "tree": ""})
        rc, out, _ = self.submit(*py("pass"))
        self.assertEqual(rc, 0)

    def test_two_worktrees_of_one_repository_can_run_at_once(self):
        repo = self.make_repo("repo")
        subprocess.run(["git", "worktree", "add", "--orphan", "-b", "wt1", str(self.base / "wt")], cwd=repo,
                       check=True, stdout=DEVNULL, stderr=DEVNULL)
        self.assertEqual(self.submit(*self.SLEEPER, cwd=repo)[0], 0)
        self.assertEqual(self.submit(*self.SLEEPER, cwd=self.base / "wt")[0], 0)
        self.assertEqual(self.submit(*self.SLEEPER, cwd=repo)[0], 4)

    def test_a_launcher_that_starts_nothing_gives_launch_failed_within_the_ack_timeout(self):
        nothing = StartsNothing()
        started = time.monotonic()
        rc, out, err = self.submit(*py("pass"), launcher=nothing, ack_timeout=0.4)
        self.assertEqual(rc, 5)
        self.assertLess(time.monotonic() - started, 10)
        job = nothing.calls[0]
        term = self.terminal(job)
        self.assertEqual(term["state"], "launch-failed")
        self.assertIn("acknowledg", term["detail"])
        self.assertFalse(any((self.root / "locks").glob("*.lock")))
        self.assertEqual(self.submit(*py("pass"), launcher=StartsNothing(), ack_timeout=0.2)[0], 5)

    def test_launcher_error_text_is_kept_in_the_launch_failed_detail(self):
        failing = StartsNothing(ok=False, detail="ReturnValue 9: access denied")
        started = time.monotonic()
        rc, out, err = self.submit(*py("pass"), launcher=failing, ack_timeout=30)
        self.assertEqual(rc, 5)
        self.assertLess(time.monotonic() - started, 10)
        self.assertIn("access denied", self.terminal(failing.calls[0])["detail"])
        self.assertIn("access denied", out + err)

    def test_a_supervisor_that_starts_after_the_timeout_never_runs_the_job(self):
        marker = self.base / "job-ran"
        late = StartsNothing()
        rc, out, err = self.submit(*py("import sys; open(sys.argv[1], 'w').close()") + [str(marker)], launcher=late,
                                   ack_timeout=0.3)
        self.assertEqual(rc, 5)
        job = late.calls[0]
        self.run_supervisor(job)
        self.assertTrue((job / "ack.json").exists())
        self.assertFalse(marker.exists())
        self.assertFalse((job / "job.json").exists())
        self.assertEqual(self.terminal(job)["state"], "launch-failed")
        self.assertFalse(any((self.root / "locks").glob("*.lock")))
        self.assertEqual(self.submit(*py("pass"))[0], 0)

    def test_an_acknowledgement_that_lands_after_launch_failed_gets_that_supervisor_killed(self):
        sleeper = subprocess.Popen(self.SLEEPER, stdin=DEVNULL, stdout=DEVNULL, stderr=DEVNULL)
        self.extra_procs = [sleeper]
        identity = sup.process_identity(sleeper.pid)
        late = StartsNothing()

        def ack_arrives_too_late(job_dir, timeout):
            sup.create_exclusive_json(Path(job_dir) / "ack.json",
                                      {"pid": sleeper.pid, "created": identity, "time": now_iso()})

        with mock.patch.object(jr, "wait_for_ack", ack_arrives_too_late):
            rc, out, err = self.submit(*py("pass"), launcher=late)
        self.assertEqual(rc, 5)
        self.assertEqual(self.terminal(late.calls[0])["state"], "launch-failed")
        self.assertIsNotNone(sleeper.wait(15))
        self.assertFalse(any((self.root / "locks").glob("*.lock")))

    def test_submit_without_a_command_fails_before_claiming_the_lock(self):
        rc, out, err = self.run_cli("submit", "--cwd", str(self.work), "--")
        self.assertEqual(rc, 2)
        rc, out, err = self.run_cli("submit", "--cwd", str(self.work))
        self.assertEqual(rc, 2)
        self.assertFalse((self.root / "jobs").exists() and any((self.root / "jobs").glob("*")))
        self.assertFalse((self.root / "locks").exists() and any((self.root / "locks").glob("*")))

    def test_submit_with_a_missing_cwd_fails_before_claiming_the_lock(self):
        rc, out, err = self.submit(*py("pass"), cwd=self.base / "does-not-exist")
        self.assertEqual(rc, 2)
        self.assertFalse((self.root / "jobs").exists() and any((self.root / "jobs").glob("*")))
        self.assertFalse((self.root / "locks").exists() and any((self.root / "locks").glob("*")))

    def test_cancel_on_a_running_job_ends_it_cancelled_and_frees_the_tree(self):
        rc, out, _ = self.submit(*self.SLEEPER)
        job_id = out.strip()
        job_dir = self.root / "jobs" / job_id
        self.assertTrue(wait_until(lambda: (job_dir / "job.json").exists()))
        job = sup.read_json(job_dir / "job.json")
        rc, out, _ = self.run_cli("cancel", job_id)
        self.assertEqual(rc, 0)
        self.assertIn("cancelled", out)
        self.assertEqual(self.state_of(job_id), "cancelled")
        self.assertTrue((job_dir / "cancel-requested").exists())
        self.assertTrue(wait_until(lambda: not sup.process_alive(job["pid"], job["created"]), timeout=15))
        self.assertFalse(any((self.root / "locks").glob("*.lock")))
        self.assertEqual(self.submit(*py("pass"))[0], 0)

    def test_cancel_on_a_finished_job_changes_nothing(self):
        rc, out, _ = self.submit(*py("pass"))
        job_id = out.strip()
        self.assertEqual(self.run_cli("wait", job_id, "--max-secs", "60")[0], 0)
        job_dir = self.root / "jobs" / job_id
        before = (job_dir / "terminal.json").read_bytes()
        rc, out, _ = self.run_cli("cancel", job_id)
        self.assertEqual(rc, 0)
        self.assertIn("succeeded", out)
        self.assertEqual((job_dir / "terminal.json").read_bytes(), before)
        self.assertFalse((job_dir / "cancel-requested").exists())


@unittest.skipUnless(WINDOWS, "the real launcher is WMI, which exists only on Windows")
class RealLauncherTest(JobRunnerCase):
    def test_a_job_submitted_from_a_short_lived_process_outlives_it_and_succeeds(self):
        env = dict(os.environ)
        started = subprocess.run(
            [sys.executable, str(RUNNER), "submit", "--cwd", str(self.work), "--label", "integration", "--json", "--",
             sys.executable, "-c", "import time; time.sleep(5); print('integration done')"],
            env=env, capture_output=True, text=True, timeout=90)
        self.assertEqual(started.returncode, 0, started.stdout + started.stderr)
        job_id = json.loads(started.stdout)["id"]
        rc, out, _ = self.run_cli("status", job_id, "--json")
        self.assertEqual(json.loads(out)["state"], "running")
        self.assertEqual(self.run_cli("wait", job_id, "--max-secs", "90")[0], 0)
        view = json.loads(self.run_cli("status", job_id, "--json")[1])
        self.assertEqual((view["state"], view["exit_code"]), ("succeeded", 0))
        self.assertIn("integration done", self.run_cli("log", job_id)[1])

    def test_the_supervisor_survives_a_kill_on_close_job_object_around_submit(self):
        wrapper = self.base / "in_job_object.py"
        wrapper.write_text(textwrap.dedent("""
            import subprocess, sys
            sys.path.insert(0, sys.argv[1])
            import _job_supervisor as sup
            job = sup._job_object_that_kills_on_close()
            if not sup._k32.AssignProcessToJobObject(job, sup._k32.GetCurrentProcess()):
                sys.exit(90)
            done = subprocess.run(sys.argv[2:], capture_output=True, text=True)
            sys.stdout.write(done.stdout)
            sys.stderr.write(done.stderr)
            sys.exit(done.returncode)
        """), encoding="utf-8")
        started = subprocess.run(
            [sys.executable, str(wrapper), str(SCRIPTS), sys.executable, str(RUNNER), "submit", "--cwd",
             str(self.work), "--json", "--", sys.executable, "-c", "import time; time.sleep(3); print('outlived')"],
            capture_output=True, text=True, timeout=90)
        self.assertEqual(started.returncode, 0, started.stdout + started.stderr)
        job_id = json.loads(started.stdout)["id"]
        self.assertEqual(self.run_cli("wait", job_id, "--max-secs", "90")[0], 0)
        view = json.loads(self.run_cli("status", job_id, "--json")[1])
        self.assertEqual((view["state"], view["exit_code"]), ("succeeded", 0))
        self.assertIn("outlived", self.run_cli("log", job_id)[1])


if __name__ == "__main__":
    unittest.main()
