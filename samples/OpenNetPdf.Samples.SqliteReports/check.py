"""Exercise both inventory routes and a disconnected HTTP client."""

import argparse
from hashlib import sha256
from http.client import HTTPConnection
import json
import os
from pathlib import Path
import re
import socket
import subprocess
import time
from urllib.parse import urlsplit


def download(port, url, path, *, direct=False):
    connection = HTTPConnection("127.0.0.1", port, timeout=90)
    try:
        start = time.perf_counter()
        connection.request("GET", url)
        with connection.getresponse() as response:
            check_headers(response)
            first = response.read(1)
            first_ms = (time.perf_counter() - start) * 1000
            assert first == b"%"
            size = 1
            digest = sha256(first)
            with path.open("wb") as output:
                output.write(first)
                while chunk := response.read(64 * 1024):
                    output.write(chunk)
                    digest.update(chunk)
                    size += len(chunk)
            elapsed_ms = (time.perf_counter() - start) * 1000
            if direct:
                assert response.chunked and response.getheader("Content-Length") is None
            else:
                assert size == int(response.getheader("Content-Length"))
        return {"bytes": size, "sha256": digest.hexdigest(), "firstBodyMs": first_ms,
                "downloadMs": elapsed_ms}
    finally:
        connection.close()


def check_headers(response):
    assert response.status == 200, response.status
    assert response.getheader("Content-Type") == "application/pdf"
    assert response.getheader("Content-Disposition") == "attachment; filename=inventory.pdf"


def disconnect(port, staging):
    connection = HTTPConnection("127.0.0.1", port, timeout=90)
    try:
        connection.connect()
        connection.sock.setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 4096)
        connection.request("GET", "/report/rows")
        with connection.getresponse() as response:
            check_headers(response)
            assert response.read(1) == b"%"
            assert len(list(staging.iterdir())) == 1, "The response must own a staged PDF at disconnect."
            connection.sock.shutdown(socket.SHUT_RDWR)
    finally:
        connection.close()
    deadline = time.monotonic() + 10
    while list(staging.iterdir()) and time.monotonic() < deadline:
        time.sleep(0.05)
    assert not list(staging.iterdir()), "The disconnected response left a staged PDF."


def arguments():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("app", type=Path)
    parser.add_argument("database", type=Path)
    parser.add_argument("font", type=Path)
    parser.add_argument("verifier", type=Path, help="Path to the DatabaseReports DLL.")
    parser.add_argument("output", type=Path, help="New folder for PDFs and check results.")
    return parser.parse_args()


def main():
    args = arguments()
    args.output.mkdir(parents=True)
    staging = args.output / "staging"
    server = subprocess.Popen(
        ["dotnet", str(args.app), str(args.database), str(args.font), str(staging)],
        env=dict(os.environ, ASPNETCORE_URLS="http://127.0.0.1:0"),
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
    )
    try:
        with (args.output / "server.log").open("w") as log:
            address = None
            for line in server.stdout:
                log.write(line)
                if match := re.search(r"Now listening on: (http://127\.0\.0\.1:[0-9]+)", line):
                    address = match[1]
                    break
            assert address, "Server exited before binding."
            port = urlsplit(address).port
            results = {}
            for shape in ("single", "rows"):
                pdf = args.output / f"{shape}.pdf"
                results[shape] = download(port, f"/report/{shape}", pdf)
                subprocess.run(["dotnet", str(args.verifier), "verify", str(pdf), "1000"],
                               check=True, timeout=90)
            assert results["single"]["sha256"] == results["rows"]["sha256"]
            disconnect(port, staging)
            results["disconnectCleanup"] = "passed"
            (args.output / "results.json").write_text(json.dumps(results, indent=2) + "\n")
            print(json.dumps(results, indent=2))
    finally:
        server.terminate()
        log, _ = server.communicate(timeout=15)
        with (args.output / "server.log").open("a") as output:
            output.write(log)


if __name__ == "__main__":
    main()
