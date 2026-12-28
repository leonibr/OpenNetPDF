"""Run the public HTTP route against separate small and malformed SQLite inputs."""
from pathlib import Path
import http.client
import os
import re
import zlib
import sqlite3
import subprocess
import tempfile
from urllib.parse import urlparse

root = Path.cwd()
cold = os.environ.get('COLD_HOST')
assembly = root / 'tests/integration/DatabaseReports/bin/Release/net10.0/DatabaseReports.dll'
with tempfile.TemporaryDirectory(dir=root / 'artifacts/database') as temp:
    directory = Path(temp)
    (directory / 'tests/fixtures').mkdir(parents=True)
    (directory / 'tests/fixtures/I11').symlink_to(root / 'tests/fixtures/I11')
    (directory / 'artifacts/database').mkdir(parents=True)
    db = sqlite3.connect(directory / 'artifacts/database/reports.db')
    db.execute('CREATE TABLE items(html TEXT)')
    db.execute('CREATE TABLE whole(html TEXT)')
    lines = [f'Item {i:04} (printable) + \\ literals' for i in range(395)]
    paragraphs = [f'<p>{text}</p>' for text in lines]
    with db:
        db.execute('INSERT INTO whole VALUES (?)', (''.join(paragraphs),))
        for start in range(0, len(lines), 7):
            db.execute('INSERT INTO items VALUES (?)', (''.join(paragraphs[start:start+7]),))

    def request(mode, valid=True, engine='stream'):
        worker = [root / cold, os.environ['COLD_MODE']] if cold else ['dotnet', assembly, engine]
        with subprocess.Popen([*worker, mode], cwd=directory,
                              stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True) as child:
            try:
                address = urlparse(child.stdout.readline().strip())
                conn = http.client.HTTPConnection(address.hostname, address.port, timeout=10)
                try:
                    conn.request('GET', '/report')
                    response = conn.getresponse()
                    data = response.read()
                    assert valid and response.status == 200 and data.endswith(b'%%EOF\n')
                    return data
                except (http.client.IncompleteRead, http.client.RemoteDisconnected, ConnectionResetError):
                    assert not valid
                    assert 'InvalidDataException' in child.stdout.readline()
                finally:
                    conn.close()
            finally:
                child.terminate()

    expected = []
    for start in range(0, len(lines), 40):
        expected.extend(['Inventory report', *lines[start:start+40], f'Page {1 + start//40}'])
    if not cold:
        one = request('single')
        assert one == request('rows')
        assert one.count(b'/Type /Page ') == 10
        decoded = [bytes.fromhex(x.decode()).decode('utf-16be') for x in re.findall(rb'<([0-9A-F]+)> Tj', one)]
        assert decoded == expected
        for engine in ('stream-literal', 'stream-helvetica', 'stream-hex'):
            output = request('single', engine=engine)
            assert output == request('rows', engine=engine)
            if engine == 'stream-hex':
                assert [bytes.fromhex(x.decode()).decode('ascii')
                        for x in re.findall(rb'<([0-9A-F]+)> Tj', output)] == expected
            else:
                escaped = [re.sub(rb'([()\\])', lambda m: b'\\' + m[0], line.encode()) for line in expected]
                assert re.findall(rb' Tm\n\((.*)\) Tj\n', output) == escaped
    for codec in ('stream-managed',) if cold else ('stream-compressed', 'stream-m9', 'stream-m10', 'stream-managed'):
        compressed = request('single', engine=codec)
        assert compressed == request('rows', engine=codec)
        streams = [zlib.decompress(compressed[m.end():m.end()+int(m[1])])
                   for m in re.finditer(rb'<</Filter/FlateDecode/Length (\d+) *>>\nstream\n', compressed)]
        assert len(streams) == 10
        assert re.findall(rb'\((.*)\) Tj\n', b''.join(streams)) == [
            re.sub(rb'([()\\])', lambda m: b'\\' + m[0], line.encode()) for line in expected]
    for suffix in ['<p>missing end', '<p>too long ' + 'a'*256 + '</p>', '<p><b>markup</b></p>', '<p>ABC&amp;D</p>', '<p>λ</p>']:
        with db:
            db.execute('UPDATE whole SET html=?', (''.join(paragraphs[:15])+suffix,))
        if not cold:
            request('single', False)
            request('single', False, 'stream-compressed')
        request('single', False, 'stream-managed')
    db.close()
    print('Passed chunk splitting, cross-row pagination, partial last page and five aborted inputs.')
