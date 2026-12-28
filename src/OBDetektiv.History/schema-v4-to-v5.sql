-- Manual observations are separate from the immutable visit versions.
CREATE TABLE maneuver_checks (
 reference_id TEXT NOT NULL REFERENCES visits(id) ON DELETE CASCADE,
 basis TEXT NOT NULL CHECK(length(basis)=64),
 first_frame INTEGER NOT NULL CHECK(first_frame > 0),
 metric TEXT NOT NULL CHECK(length(metric) BETWEEN 1 AND 32),
 higher INTEGER NOT NULL CHECK(higher IN (0,1)),
 cause TEXT NOT NULL CHECK(length(cause) BETWEEN 1 AND 64),
 outcome TEXT NOT NULL CHECK(outcome IN ('Supports','Contradicts','Inconclusive')),
 note TEXT NOT NULL CHECK(length(note)<=400),
 saved_utc TEXT NOT NULL,
 PRIMARY KEY (reference_id, basis, first_frame, metric, higher, cause)
) WITHOUT ROWID;
PRAGMA user_version=5;
