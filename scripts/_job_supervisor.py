"""Supervisor for one durable job, plus the file and process primitives job-runner.py shares with it.

Usage (started by job-runner.py through the OS, not by hand):
    python scripts/_job_supervisor.py <job-dir>

Everything the supervisor needs is in <job-dir>/meta.json. It never reads the environment of
whoever launched it, because a WMI-launched process gets the user's logon environment, not the
caller's. It:
  1. creates ack.json (its pid and creation time) exclusively, then exits without starting the job
     if terminal.json already exists (the submit that launched it gave up waiting);
  2. reads the `--env` values from env.json and deletes that file;
  3. starts the job with a clean environment, in a Windows Job Object that kills the whole tree
     when the supervisor dies (a new session on POSIX), and records the job's pid in job.json;
  4. copies the job's combined stdout and stderr into out.log as UTF-8;
  5. writes terminal.json once (succeeded or failed) and releases the tree lock.

The job's environment is the user's default environment (Windows: the block CreateEnvironmentBlock
builds for the current token; POSIX: HOME, USER, LOGNAME, PATH, SHELL, LANG, TMPDIR from the
supervisor's own environment), then the NAME=value pairs `submit --env` copied into env.json, then
PYTHONUNBUFFERED=1 and PYTHONUTF8=1 so a Python job's log fills as it runs.

Terminal state is written exactly once, by exclusive create, so the first writer wins: this
supervisor for succeeded/failed, `submit` for launch-failed, `cancel` for cancelled. Readers never
write.

A tree lock is removed only under lock_guard, by a holder that re-reads it there, so a stale-lock
reclaim and a release cannot remove a lock that another submit has just created.
"""
from __future__ import annotations

import codecs
import contextlib
import json
import os
import signal
import subprocess
import sys
import threading
import time
import traceback
from datetime import datetime, timezone

WINDOWS = sys.platform == "win32"
POSIX_BASE_ENV = ("HOME", "USER", "LOGNAME", "PATH", "SHELL", "LANG", "TMPDIR")
GUARD_TIMEOUT_SECS = 30.0


def now_iso() -> str:
    return datetime.now(timezone.utc).isoformat(timespec="seconds")


def encode_json(obj) -> bytes:
    return (json.dumps(obj, indent=2, sort_keys=True) + "\n").encode("utf-8")


def read_json(path):
    try:
        with open(path, "rb") as fh:
            data = json.loads(fh.read().decode("utf-8"))
    except (OSError, ValueError):
        return None
    return data if isinstance(data, dict) else None


def write_json_atomic(path, obj, mode=0o666) -> None:
    tmp = f"{path}.{os.getpid()}.tmp"
    flags = os.O_WRONLY | os.O_CREAT | os.O_TRUNC | getattr(os, "O_BINARY", 0)
    with os.fdopen(os.open(tmp, flags, mode), "wb") as fh:
        fh.write(encode_json(obj))
    os.replace(tmp, path)


def create_exclusive_json(path, obj) -> bool:
    """Create path with obj as its content, whole or not at all; False when path already exists.

    The content goes to a temporary name first and is hard-linked into place, so a reader never
    sees a half-written file and two writers cannot both win."""
    tmp = f"{path}.{os.getpid()}.{threading.get_ident()}.tmp"
    with open(tmp, "wb") as fh:
        fh.write(encode_json(obj))
    try:
        os.link(tmp, path)
        return True
    except FileExistsError:
        return False
    finally:
        os.unlink(tmp)


def discard(path) -> None:
    try:
        os.unlink(path)
    except OSError:
        pass


@contextlib.contextmanager
def lock_guard(lock_path):
    """Hold an OS lock on <lock_path>.guard; the guard file is never deleted."""
    with open(f"{os.fspath(lock_path)}.guard", "a+b") as fh:
        if WINDOWS:
            import msvcrt
            deadline = time.monotonic() + GUARD_TIMEOUT_SECS
            while True:
                fh.seek(0)
                try:
                    msvcrt.locking(fh.fileno(), msvcrt.LK_NBLCK, 1)
                    break
                except OSError:
                    if time.monotonic() >= deadline:
                        raise
                    time.sleep(0.02)
            try:
                yield
            finally:
                fh.seek(0)
                msvcrt.locking(fh.fileno(), msvcrt.LK_UNLCK, 1)
        else:
            import fcntl
            fcntl.flock(fh.fileno(), fcntl.LOCK_EX)
            try:
                yield
            finally:
                fcntl.flock(fh.fileno(), fcntl.LOCK_UN)


if WINDOWS:
    import ctypes
    from ctypes import wintypes

    _k32 = ctypes.WinDLL("kernel32", use_last_error=True)
    _adv = ctypes.WinDLL("advapi32", use_last_error=True)
    _userenv = ctypes.WinDLL("userenv", use_last_error=True)

    _k32.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
    _k32.OpenProcess.restype = wintypes.HANDLE
    _k32.CloseHandle.argtypes = [wintypes.HANDLE]
    _k32.CloseHandle.restype = wintypes.BOOL
    _k32.GetCurrentProcess.restype = wintypes.HANDLE
    _k32.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
    _k32.WaitForSingleObject.restype = wintypes.DWORD
    _k32.TerminateProcess.argtypes = [wintypes.HANDLE, wintypes.UINT]
    _k32.TerminateProcess.restype = wintypes.BOOL
    _k32.GetProcessTimes.argtypes = [wintypes.HANDLE] + [ctypes.POINTER(wintypes.FILETIME)] * 4
    _k32.GetProcessTimes.restype = wintypes.BOOL
    _k32.CreateJobObjectW.argtypes = [ctypes.c_void_p, wintypes.LPCWSTR]
    _k32.CreateJobObjectW.restype = wintypes.HANDLE
    _k32.SetInformationJobObject.argtypes = [wintypes.HANDLE, ctypes.c_int, ctypes.c_void_p, wintypes.DWORD]
    _k32.SetInformationJobObject.restype = wintypes.BOOL
    _k32.AssignProcessToJobObject.argtypes = [wintypes.HANDLE, wintypes.HANDLE]
    _k32.AssignProcessToJobObject.restype = wintypes.BOOL
    _adv.OpenProcessToken.argtypes = [wintypes.HANDLE, wintypes.DWORD, ctypes.POINTER(wintypes.HANDLE)]
    _adv.OpenProcessToken.restype = wintypes.BOOL
    _userenv.CreateEnvironmentBlock.argtypes = [ctypes.POINTER(ctypes.c_void_p), wintypes.HANDLE, wintypes.BOOL]
    _userenv.CreateEnvironmentBlock.restype = wintypes.BOOL
    _userenv.DestroyEnvironmentBlock.argtypes = [ctypes.c_void_p]
    _userenv.DestroyEnvironmentBlock.restype = wintypes.BOOL

    PROCESS_TERMINATE = 0x0001
    PROCESS_SET_QUOTA = 0x0100
    PROCESS_QUERY_LIMITED_INFORMATION = 0x1000
    SYNCHRONIZE = 0x00100000
    TOKEN_DUPLICATE = 0x0002
    TOKEN_IMPERSONATE = 0x0004
    TOKEN_QUERY = 0x0008
    WAIT_OBJECT_0 = 0
    CREATE_NO_WINDOW = 0x08000000
    JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000
    JobObjectExtendedLimitInformation = 9

    class _BasicLimits(ctypes.Structure):
        _fields_ = [("PerProcessUserTimeLimit", ctypes.c_int64), ("PerJobUserTimeLimit", ctypes.c_int64),
                    ("LimitFlags", wintypes.DWORD), ("MinimumWorkingSetSize", ctypes.c_size_t),
                    ("MaximumWorkingSetSize", ctypes.c_size_t), ("ActiveProcessLimit", wintypes.DWORD),
                    ("Affinity", ctypes.c_size_t), ("PriorityClass", wintypes.DWORD),
                    ("SchedulingClass", wintypes.DWORD)]

    class _IoCounters(ctypes.Structure):
        _fields_ = [(name, ctypes.c_uint64) for name in (
            "ReadOperationCount", "WriteOperationCount", "OtherOperationCount",
            "ReadTransferCount", "WriteTransferCount", "OtherTransferCount")]

    class _ExtendedLimits(ctypes.Structure):
        _fields_ = [("BasicLimitInformation", _BasicLimits), ("IoInfo", _IoCounters),
                    ("ProcessMemoryLimit", ctypes.c_size_t), ("JobMemoryLimit", ctypes.c_size_t),
                    ("PeakProcessMemoryUsed", ctypes.c_size_t), ("PeakJobMemoryUsed", ctypes.c_size_t)]

    def _open_live(pid: int, access: int):
        handle = _k32.OpenProcess(access | SYNCHRONIZE, False, pid)
        if not handle:
            return None
        if _k32.WaitForSingleObject(handle, 0) == WAIT_OBJECT_0:
            _k32.CloseHandle(handle)
            return None
        return handle

    def _creation_time(handle):
        created, exited, kernel, user = (wintypes.FILETIME() for _ in range(4))
        if not _k32.GetProcessTimes(handle, ctypes.byref(created), ctypes.byref(exited),
                                    ctypes.byref(kernel), ctypes.byref(user)):
            return None
        return str((created.dwHighDateTime << 32) | created.dwLowDateTime)


def process_identity(pid: int):
    if not isinstance(pid, int) or pid <= 0:
        return None
    if WINDOWS:
        handle = _open_live(pid, PROCESS_QUERY_LIMITED_INFORMATION)
        if not handle:
            return None
        try:
            return _creation_time(handle)
        finally:
            _k32.CloseHandle(handle)
    try:
        if sys.platform.startswith("linux"):
            with open(f"/proc/{pid}/stat", encoding="utf-8", errors="replace") as fh:
                fields = fh.read().rsplit(")", 1)[1].split()
            return None if fields[0] == "Z" else fields[19]
        out = subprocess.run(["ps", "-o", "stat=,lstart=", "-p", str(pid)], capture_output=True, text=True).stdout.split()
        return None if not out or out[0].startswith("Z") else " ".join(out[1:])
    except (OSError, IndexError):
        return None


def process_alive(pid, identity) -> bool:
    return identity is not None and process_identity(pid) == identity


def terminate_process(pid, identity) -> bool:
    if not process_alive(pid, identity):
        return True
    if WINDOWS:
        handle = _open_live(pid, PROCESS_TERMINATE | PROCESS_QUERY_LIMITED_INFORMATION)
        if not handle:
            return True
        try:
            if _creation_time(handle) != identity:
                return True
            _k32.TerminateProcess(handle, 1)
            return _k32.WaitForSingleObject(handle, 10000) == WAIT_OBJECT_0
        finally:
            _k32.CloseHandle(handle)
    try:
        os.kill(pid, signal.SIGKILL)
    except ProcessLookupError:
        pass
    return not process_alive(pid, identity)


def release_lock(lock_path, job_id) -> None:
    held = read_json(lock_path)
    if not held or held.get("job") != job_id:
        return
    with lock_guard(lock_path):
        held = read_json(lock_path)
        if held and held.get("job") == job_id:
            discard(lock_path)


def record_terminal(job_dir, state, exit_code=None, detail="", started=None) -> bool:
    return create_exclusive_json(os.path.join(os.fspath(job_dir), "terminal.json"), {
        "state": state, "exit_code": exit_code, "started": started, "ended": now_iso(), "detail": detail})


def release_job_lock(job_dir) -> None:
    meta = read_json(os.path.join(os.fspath(job_dir), "meta.json")) or {}
    if meta.get("lock"):
        release_lock(meta["lock"], meta.get("id"))


def write_terminal(job_dir, state, exit_code=None, detail="", started=None) -> bool:
    won = record_terminal(job_dir, state, exit_code, detail, started)
    release_job_lock(job_dir)
    return won


def job_environment(allowlisted: dict) -> dict:
    env = windows_logon_environment() if WINDOWS else {k: os.environ[k] for k in POSIX_BASE_ENV if k in os.environ}
    for name, value in allowlisted.items():
        # Windows names are case-insensitive: a caller's "Path" must replace the block's "PATH".
        for existing in [k for k in env if (k.upper() == name.upper() if WINDOWS else k == name)]:
            del env[existing]
        env[name] = value
    env["PYTHONUNBUFFERED"] = "1"
    env["PYTHONUTF8"] = "1"
    return env


def windows_logon_environment() -> dict:
    token = wintypes.HANDLE()
    if not _adv.OpenProcessToken(_k32.GetCurrentProcess(), TOKEN_DUPLICATE | TOKEN_IMPERSONATE | TOKEN_QUERY,
                                 ctypes.byref(token)):
        raise OSError(ctypes.get_last_error(), "OpenProcessToken failed")
    block = ctypes.c_void_p()
    try:
        if not _userenv.CreateEnvironmentBlock(ctypes.byref(block), token, False):
            raise OSError(ctypes.get_last_error(), "CreateEnvironmentBlock failed")
        env, addr = {}, block.value
        while True:
            entry = ctypes.wstring_at(addr)
            if not entry:
                break
            addr += (len(entry) + 1) * 2
            name, _, value = entry.partition("=")
            if name:
                env[name] = value
        _userenv.DestroyEnvironmentBlock(block)
        return env
    finally:
        _k32.CloseHandle(token)


def _job_object_that_kills_on_close():
    handle = _k32.CreateJobObjectW(None, None)
    limits = _ExtendedLimits()
    limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
    if not handle or not _k32.SetInformationJobObject(handle, JobObjectExtendedLimitInformation,
                                                      ctypes.byref(limits), ctypes.sizeof(limits)):
        raise OSError(ctypes.get_last_error(), "could not create the Job Object")
    return handle


def _put_in_job_object(job_object, pid: int) -> None:
    handle = _k32.OpenProcess(PROCESS_SET_QUOTA | PROCESS_TERMINATE, False, pid)
    try:
        if not handle or not _k32.AssignProcessToJobObject(job_object, handle):
            raise OSError(ctypes.get_last_error(), "could not place the job in the Job Object")
    finally:
        if handle:
            _k32.CloseHandle(handle)


def _copy_output(pipe, log) -> None:
    decoder = codecs.getincrementaldecoder("utf-8")(errors="replace")
    while True:
        chunk = pipe.read1(65536)
        if not chunk:
            break
        log.write(decoder.decode(chunk).encode("utf-8"))
        log.flush()
    log.write(decoder.decode(b"", final=True).encode("utf-8"))
    log.flush()


def supervise(job_dir: str) -> int:
    meta = read_json(os.path.join(job_dir, "meta.json"))
    if meta is None:
        return 1
    me = os.getpid()
    if not create_exclusive_json(os.path.join(job_dir, "ack.json"),
                                 {"pid": me, "created": process_identity(me), "time": now_iso()}):
        return 0
    env_file = os.path.join(job_dir, "env.json")
    if os.path.exists(os.path.join(job_dir, "terminal.json")):
        discard(env_file)
        return 0
    values = read_json(env_file) or {}
    discard(env_file)
    started = now_iso()
    with open(os.path.join(job_dir, "out.log"), "ab") as log:
        try:
            missing = [name for name in meta.get("env") or [] if name not in values]
            if missing:
                raise ValueError(f"env.json has no value for {', '.join(missing)}")
            env = job_environment(values)
            job_object = _job_object_that_kills_on_close() if WINDOWS else None
            kwargs = {"creationflags": CREATE_NO_WINDOW} if WINDOWS else {"start_new_session": True}
            proc = subprocess.Popen(meta["argv"], cwd=meta["cwd"], env=env, stdin=subprocess.DEVNULL,
                                    stdout=subprocess.PIPE, stderr=subprocess.STDOUT, **kwargs)
        except (OSError, ValueError) as exc:
            problem = f"could not start {meta['argv'][0]}: {exc}"
            log.write((problem + "\n").encode("utf-8"))
            write_terminal(job_dir, "failed", detail=problem, started=started)
            return 0
        try:
            if job_object is not None:
                _put_in_job_object(job_object, proc.pid)
        except OSError as exc:
            proc.kill()
            proc.wait()
            write_terminal(job_dir, "failed", detail=str(exc), started=started)
            return 0
        write_json_atomic(os.path.join(job_dir, "job.json"), {"pid": proc.pid, "created": process_identity(proc.pid)})
        copier = threading.Thread(target=_copy_output, args=(proc.stdout, log), daemon=True)
        copier.start()
        code = proc.wait()
        copier.join(timeout=2)
    write_terminal(job_dir, "succeeded" if code == 0 else "failed", exit_code=code, started=started)
    return 0


def main(argv=None) -> int:
    argv = sys.argv[1:] if argv is None else argv
    if len(argv) != 1:
        print(__doc__, file=sys.stderr)
        return 2
    job_dir = os.path.abspath(argv[0])
    try:
        return supervise(job_dir)
    except Exception:
        write_terminal(job_dir, "failed", detail=traceback.format_exc(limit=5))
        return 1


if __name__ == "__main__":
    sys.exit(main())
