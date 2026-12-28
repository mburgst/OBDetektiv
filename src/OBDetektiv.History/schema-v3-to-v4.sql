ALTER TABLE visits ADD COLUMN restored_from INTEGER CHECK(restored_from > 0 AND restored_from < revision);

CREATE TABLE visit_versions (
 id TEXT NOT NULL REFERENCES visits(id) ON DELETE CASCADE,
 revision INTEGER NOT NULL CHECK(revision > 0),
 saved_utc TEXT NOT NULL,
 origin TEXT NOT NULL CHECK(origin IN ('Empty','Example','Experimental','Import')),
 vehicle_label TEXT NOT NULL,
 restored_from INTEGER CHECK(restored_from > 0 AND restored_from < revision),
 size INTEGER NOT NULL CHECK(size BETWEEN 1 AND 16777216),
 digest BLOB NOT NULL CHECK(length(digest) = 32),
 blocks BLOB NOT NULL CHECK(length(blocks) BETWEEN 32 AND 16416 AND length(blocks) % 32 = 0),
 PRIMARY KEY(id, revision)
);

CREATE TABLE visit_blocks (
 id TEXT NOT NULL REFERENCES visits(id) ON DELETE CASCADE,
 digest BLOB NOT NULL CHECK(length(digest) = 32),
 data BLOB NOT NULL CHECK(length(data) BETWEEN 1 AND 32768),
 PRIMARY KEY(id, digest)
);
PRAGMA user_version=4;
