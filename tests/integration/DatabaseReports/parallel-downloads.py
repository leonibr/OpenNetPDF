"""Exercise simultaneous consumers of the same prepared report on Linux."""
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
from http.client import HTTPConnection
from pathlib import Path
from subprocess import Popen, PIPE, DEVNULL
from urllib.parse import urlparse
import os
import sys
import socket
import time

worker = 'tests/integration/DatabaseReports/bin/Release/net10.0/DatabaseReports.dll'
expected = 'e96ba6f2196269de3b9906e6dd4d05794b722cfa7e81123b99b282ec7d7645c4'
engine = sys.argv[1] if len(sys.argv) > 1 else 'stream'
if engine == 'stream-managed' or (engine.startswith('stream-m') and engine[8:].isdigit()):
    expected = sha256(Path(f'artifacts/database/ten/{engine}-single.pdf').read_bytes()).hexdigest()
if engine == 'stream-compressed':
    expected = sha256(Path('artifacts/database/ten/stream-compressed-single.pdf').read_bytes()).hexdigest()
command = ['dotnet', worker, engine]
if 'COLD_HOST' in os.environ:
    command = [os.environ['COLD_HOST'], engine]
    expected = '3e884aa1472694321e59daa0fc1c8732196a1f190974c82949f13b61e31d6aab'
for mode in ['single', 'rows']:
    with Popen([*command, mode], stdout=PIPE, stderr=DEVNULL,
               text=True, env={**os.environ, 'REPORT_PROBE': '0'}) as server:
        try:
            url = urlparse(server.stdout.readline().strip())

            def download():
                connection = HTTPConnection(url.hostname, url.port, timeout=30)
                try:
                    connection.request('GET', '/report')
                    response = connection.getresponse()
                    assert response.status == 200
                    digest = sha256()
                    while chunk := response.read(65536):
                        digest.update(chunk)
                    assert digest.hexdigest() == expected
                finally:
                    connection.close()

            with socket.socket() as stalled:
                stalled.settimeout(10)
                stalled.setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 8192)
                stalled.connect((url.hostname, url.port))
                stalled.sendall(b'GET /report HTTP/1.1\r\nHost: localhost\r\n\r\n')
                assert stalled.recv(1024).startswith(b'HTTP/1.1 200')
                with ThreadPoolExecutor(3) as pool:
                    jobs = [pool.submit(download) for _ in range(3)]
                    for job in jobs:
                        job.result()
            download()
            for _ in range(100):
                if not any(path.resolve().name == 'reports.db'
                           for path in Path(f'/proc/{server.pid}/fd').iterdir()):
                    break
                time.sleep(0.05)
            else:
                raise AssertionError('SQLite file still open after disconnect')
            print(mode, 'three parallel downloads and one after disconnect passed')
        finally:
            server.terminate()
