CREATE TABLE visits (
 id TEXT PRIMARY KEY NOT NULL,
 vehicle_id TEXT REFERENCES vehicles(id) ON DELETE RESTRICT,
 started_utc TEXT NOT NULL,
 saved_utc TEXT NOT NULL,
 revision INTEGER NOT NULL CHECK(revision > 0),
 origin TEXT NOT NULL CHECK(origin IN ('Empty','Example','Experimental','Import')),
 vehicle_label TEXT NOT NULL,
 payload BLOB NOT NULL CHECK(length(payload) BETWEEN 1 AND 16777216)
);
CREATE INDEX visits_vehicle_time ON visits(vehicle_id, saved_utc DESC, id);
PRAGMA user_version=3;
