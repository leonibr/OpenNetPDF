"""Compare package-only SQLite report downloads on Linux with fresh workers."""

from contextlib import contextmanager
from hashlib import sha256
from http.client import HTTPConnection, IncompleteRead
import json
import os
from pathlib import Path
import re
import socket
import subprocess
import time

from check import arguments, check_headers, download


# DatabaseReports baseline, ABeeZee, archived Core alpha.3.
EXPECTED = "1a25ae60a9ce1bb9d5b90bd5b2a58d1e8998c1968ab82f43ddcf0f7c4c3860b3"


def wait_for(probe, timeout=15):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if result := probe():
            return result
        time.sleep(0.01)
    raise TimeoutError("Timed out waiting for worker. Inspect its log.")


@contextmanager
def worker(args, mode, name):
    log = args.output / f"{name}.log"
    staging = args.output / "staging"
    with log.open("w") as output:
        server = subprocess.Popen(
            ["dotnet", args.app, args.database, args.font, staging, mode],
            env=dict(os.environ, ASPNETCORE_URLS="http://127.0.0.1:0"),
            stdout=output, stderr=subprocess.STDOUT,
        )
        try:
            address = wait_for(lambda: re.search(
                r"Now listening on: http://127\.0\.0\.1:(\d+)", log.read_text()))
            yield server.pid, int(address[1]), log
            assert server.poll() is None
            assert not list(staging.iterdir())
            assert not holds_database(server.pid, args.database.resolve())
        finally:
            server.terminate()
            try:
                server.wait(timeout=15)
            except subprocess.TimeoutExpired:
                server.kill()
                server.wait()
                raise


def holds_database(pid, database):
    for fd in Path(f"/proc/{pid}/fd").iterdir():
        try:
            if fd.readlink() == database:
                return True
        except FileNotFoundError:
            pass
    return False


def memory(pid, key):
    status = Path(f"/proc/{pid}/status").read_text()
    return int(re.search(rf"^{key}:\s+(\d+) kB", status, re.M)[1]) * 1024


def measured(args, mode, shape, iteration):
    with worker(args, mode, f"{iteration}-{shape}-{mode}") as (pid, port, log):
        idle = memory(pid, "VmRSS")
        result = download(port, f"/report/{shape}", args.output / f"{shape}.pdf",
                          direct=mode == "direct")
        metrics = wait_for(lambda: re.search(r"Allocated=(\d+) Canceled=False", log.read_text()))
        return dict(result, mode=mode, shape=shape, iteration=iteration,
                    allocated=int(metrics[1]), idleRss=idle, rssGrowth=memory(pid, "VmHWM") - idle)


def disconnect(args, mode, during_read):
    phase = "input" if during_read else "body"
    with worker(args, mode, f"disconnect-{mode}-{phase}") as (pid, port, log):
        client = HTTPConnection("127.0.0.1", port, timeout=90)
        try:
            client.connect()
            client.sock.setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 4096)
            client.request("GET", "/report/rows")
            if during_read:
                wait_for(lambda: holds_database(pid, args.database.resolve()))
                client.sock.shutdown(socket.SHUT_RDWR)
            else:
                with client.getresponse() as response:
                    check_headers(response)
                    assert response.read(1) == b"%"
                    assert not holds_database(pid, args.database.resolve())
                    if mode != "direct":
                        assert len(list((args.output / "staging").iterdir())) == 1
                    client.sock.shutdown(socket.SHUT_RDWR)
        finally:
            client.close()
        wait_for(lambda: "Canceled=True" in log.read_text())


def output_limit(args, mode):
    with worker(args, mode + "-limit", f"limit-{mode}") as (_, port, log):
        client = HTTPConnection("127.0.0.1", port, timeout=90)
        try:
            client.request("GET", "/report/single")
            with client.getresponse() as response:
                if mode == "staged":
                    assert response.status == 500 and not response.read()
                else:
                    check_headers(response)
                    assert response.chunked and response.read(5) == b"%PDF-"
                    try:
                        while response.read(65536):
                            pass
                    except (ConnectionResetError, IncompleteRead):
                        pass
                    else:
                        raise AssertionError("A partial PDF appeared to finish normally.")
            wait_for(lambda: "MaxOutputBytes" in log.read_text())
        finally:
            client.close()


def boundaries(args):
    for mode in ("buffered", "staged", "direct"):
        disconnect(args, mode, during_read=True)
        disconnect(args, mode, during_read=False)
        if mode != "buffered":
            output_limit(args, mode)
    print("Cancellation, output limits and cleanup passed.")


def main():
    if not __debug__:
        raise RuntimeError("Assertions must be enabled.")
    args = arguments()
    args.output.mkdir(parents=True)
    modes = ["buffered", "staged", "direct"]
    with (args.output / "results.jsonl").open("w") as output:
        for index in range(3):
            for shape in ("single", "rows"):
                for mode in modes[index:] + modes[:index]:
                    result = measured(args, mode, shape, index + 1)
                    assert result["bytes"] == 14_067_801 and result["sha256"] == EXPECTED
                    print(json.dumps(result), file=output, flush=True)
                    print(json.dumps(result), flush=True)
    for shape in ("single", "rows"):
        path = args.output / f"{shape}.pdf"
        assert sha256(path.read_bytes()).hexdigest() == EXPECTED
        subprocess.run(["dotnet", args.verifier, "verify", path, "1000"], check=True, timeout=90)
    boundaries(args)


if __name__ == "__main__":
    main()
