#!/usr/bin/env python3
"""Independent SQLite schema/query smoke test, no .NET or hardware required."""
from contextlib import closing
import pathlib
import sqlite3
import tempfile

root = pathlib.Path(__file__).resolve().parents[1]
schema = (root / 'src/OBDetektiv.History/schema.sql').read_text(encoding='utf-8')
with tempfile.TemporaryDirectory() as tmp:
    db = pathlib.Path(tmp) / 'history.db'
    with closing(sqlite3.connect(db)) as c, c:
        c.execute('PRAGMA foreign_keys=ON')
        c.executescript(schema)
        assert c.execute('PRAGMA user_version').fetchone() == (1,)
        assert c.execute('PRAGMA integrity_check').fetchone() == ('ok',)
        c.execute('INSERT INTO vehicles VALUES ($id,$label,$model,$engine,$year,$trans,$date)',
                  dict(id='v1', label="test ' profile", model='Q5', engine='TDI', year=2010, trans='unknown', date='2026-01-01T00:00:00.0000000+00:00'))
        entry_sql = 'INSERT INTO entries VALUES ($id,$v,$k,$s,$c,$a,$m,$t,$p)'
        def add(id, day, v='v1', mileage=218000, kind='telemetry'):
            date=f'2026-12-{day:02d}T00:00:00.0000000+00:00'
            c.execute(entry_sql, dict(id=id,v=v,k=kind,s='simulation',c=date,a=date,m=mileage,t='test',p='{}'))
        add('first', 1)
        add('second', 2)
        assert [x[0] for x in c.execute('SELECT id FROM entries WHERE vehicle_id=$v ORDER BY captured_utc DESC,id LIMIT $n', {'v':'v1','n':500})] == ['second','first']
        for args in [('orphan',3,'missing',0,'telemetry'),('negative',3,'v1',-1,'telemetry'),('unknown',3,'v1',0,'bad')]:
            try:
                add(*args)
            except sqlite3.IntegrityError:
                pass
            else:
                raise AssertionError('Invalid entry accepted')
        try:
            c.execute('DELETE FROM vehicles WHERE id=$id', {'id':'v1'})
        except sqlite3.IntegrityError:
            pass
        else:
            raise AssertionError('Vehicle with entries deleted')
    with closing(sqlite3.connect(db)) as c, c:
        c.execute('PRAGMA foreign_keys=ON')
        assert c.execute('SELECT COUNT(*) FROM entries').fetchone() == (2,)
        c.execute('DELETE FROM entries WHERE id=$id', {'id':'first'})
        assert c.execute('SELECT COUNT(*) FROM entries').fetchone() == (1,)
print('PASS: SQLite schema version, integrity, parameterized insert, sorting, persistence, foreign keys, checks, restricted deletion and entry deletion.')
print('Scope: Python SQLite only; no C# provider, GUI or vehicle tested.')
