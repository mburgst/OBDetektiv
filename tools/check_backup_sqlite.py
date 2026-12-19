#!/usr/bin/env python3
"""Independent SQLite online-backup smoke test; not the C# implementation."""
from pathlib import Path
import sqlite3
import tempfile

schema = (Path(__file__).resolve().parents[1] / 'src/OBDetektiv.History/schema.sql').read_text(encoding='utf-8')
with tempfile.TemporaryDirectory() as tmp:
    source = Path(tmp) / 'history.db'
    backup = Path(tmp) / 'backup.db'
    restored = Path(tmp) / 'restored.db'
    src = sqlite3.connect(source)
    try:
        src.execute('PRAGMA foreign_keys=ON')
        assert src.execute('PRAGMA journal_mode=WAL').fetchone()[0] == 'wal'
        src.execute('PRAGMA wal_autocheckpoint=0')
        src.executescript(schema)
        src.execute('INSERT INTO vehicles VALUES (?,?,?,?,?,?,?)', ('v','fixture','Q5','TDI',2010,'unknown','2026-01-01'))
        src.execute('INSERT INTO entries VALUES (?,?,?,?,?,?,?,?,?)', ('e','v','maintenance','manual-note','2026-01-01','2026-01-01',218000,'fixture','{}'))
        src.commit()
        assert Path(str(source)+'-wal').stat().st_size > 0
        dst = sqlite3.connect(backup)
        try:
            src.backup(dst)
            assert dst.execute('PRAGMA integrity_check').fetchall() == [('ok',)]
            assert dst.execute('PRAGMA foreign_key_check').fetchall() == []
            assert dst.execute('PRAGMA user_version').fetchone() == (1,)
            assert dst.execute('PRAGMA journal_mode=DELETE').fetchone() == ('delete',)
            assert dst.execute('SELECT id FROM entries').fetchall() == [('e',)]
        finally:
            dst.close()
        assert not Path(str(backup)+'-wal').exists()
        src.execute('DELETE FROM entries WHERE id=?', ('e',)); src.commit()
        assert src.execute('SELECT id FROM entries').fetchall() == []
        old = sqlite3.connect(backup)
        new = sqlite3.connect(restored)
        try:
            old.backup(new)
            assert new.execute('SELECT id FROM entries').fetchall() == [('e',)]
            assert new.execute('PRAGMA integrity_check').fetchall() == [('ok',)]
        finally:
            old.close(); new.close()
    finally:
        src.close()
print('PASS: Python SQLite online backup includes committed WAL data, standalone copy, integrity, foreign keys, independent restoration and source separation.')
print('Scope: SQLite engine behavior only. C# provider, path guards, GUI, and scripts not executed.')
