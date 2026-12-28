"""Generate matched SQLite slices. Every small row holds 40 paragraphs."""
import sqlite3
from pathlib import Path

folder = Path('artifacts/combined')
folder.mkdir(parents=True, exist_ok=True)
with sqlite3.connect('file:artifacts/database/reports.db?mode=ro', uri=True) as source:
    html = source.execute('select html from whole').fetchone()[0]
assert len(html)==3240000
for pages in (1,2,4,10,20):
    fragment = html[:3240*pages]
    with sqlite3.connect(folder/f'{pages}.db') as db:
        for table in ('whole','items'):
            db.execute(f'CREATE TABLE IF NOT EXISTS {table}(html TEXT)')
            db.execute(f'DELETE FROM {table}')
        db.execute('INSERT INTO whole VALUES (?)',(fragment,))
        db.executemany('INSERT INTO items VALUES (?)',[(fragment[i:i+3240],) for i in range(0,len(fragment),3240)])
