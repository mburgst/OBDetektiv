-- Independent controls affect source availability only, never the comparison basis.
CREATE TABLE measurement_controls (
 vehicle_id TEXT NOT NULL REFERENCES vehicles(id) ON DELETE CASCADE,
 context TEXT NOT NULL CHECK(length(context)=64),
 visit_id TEXT NOT NULL REFERENCES visits(id) ON DELETE CASCADE,
 revision INTEGER NOT NULL CHECK(revision>0),
 start_utc TEXT NOT NULL,
 end_utc TEXT NOT NULL,
 frame INTEGER NOT NULL CHECK(frame BETWEEN 1 AND 3600),
 captured_utc TEXT NOT NULL CHECK(captured_utc BETWEEN start_utc AND end_utc),
 channels TEXT NOT NULL CHECK(length(channels) BETWEEN 1 AND 512),
 pressure INTEGER NOT NULL CHECK(pressure IN (0,1)),
 PRIMARY KEY (vehicle_id,context,end_utc)
) WITHOUT ROWID;
PRAGMA user_version=7;
