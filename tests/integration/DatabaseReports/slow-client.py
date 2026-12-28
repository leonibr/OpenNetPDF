"""Linux integration check for backpressure without the first-page test gate."""
from pathlib import Path
from select import select
from subprocess import Popen, PIPE, DEVNULL
from urllib.parse import urlparse
import os
import socket
import time

worker = 'tests/integration/DatabaseReports/bin/Release/net10.0/DatabaseReports.dll'
for mode in ['single', 'rows']:
    with Popen(['dotnet', worker, 'stream', mode], stdout=PIPE, stderr=DEVNULL,
               text=True, env={**os.environ, 'REPORT_PROBE': '0'}) as server:
        try:
            url = urlparse(server.stdout.readline().strip())
            handles = Path('/proc') / str(server.pid) / 'fd'

            def database_files():
                targets = []
                for path in handles.iterdir():
                    try:
                        target = os.readlink(path)
                    except FileNotFoundError:
                        continue
                    if '/artifacts/database/' in target:
                        targets.append(Path(target).name)
                return targets

            with socket.socket() as client:
                client.settimeout(10)
                client.setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 8192)
                client.connect((url.hostname, url.port))
                client.sendall(b'GET /report HTTP/1.1\r\nHost: localhost\r\n\r\n')
                assert select([server.stdout], [], [], 10)[0]
                assert server.stdout.readline().startswith('FIRST 1 ')
                # Keep the receive window full for much longer than an ordinary download.
                time.sleep(2)
                assert database_files() == ['reports.db']
                assert not select([server.stdout], [], [], 0)[0]
            assert select([server.stdout], [], [], 10)[0]
            result = server.stdout.readline().split()
            assert result[0] == 'ERROR' and 0 < int(result[2]) < 3240000, result
            assert not database_files()
            print(mode, 'disconnected after', result[1], 'rows and', result[2], 'input bytes', result[3])
        finally:
            server.terminate()
