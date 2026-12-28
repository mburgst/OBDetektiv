-- Scheduling preferences are independent of immutable measurements and manual decisions.
CREATE TABLE countercheck_settings (
 vehicle_id TEXT PRIMARY KEY NOT NULL REFERENCES vehicles(id) ON DELETE CASCADE,
 minutes INTEGER CHECK(minutes IS NULL OR (typeof(minutes)='integer' AND minutes BETWEEN 1 AND 1440)),
 sources INTEGER NOT NULL CHECK(typeof(sources)='integer' AND sources BETWEEN 0 AND 63)
) WITHOUT ROWID;
PRAGMA user_version=6;
