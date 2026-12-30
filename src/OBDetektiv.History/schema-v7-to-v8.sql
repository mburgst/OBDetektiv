-- Keep the reviewed inputs once. Answering and undo only change the journal.
CREATE TABLE cruise_guides (
 vehicle_id TEXT NOT NULL REFERENCES vehicles(id) ON DELETE CASCADE,
 basis TEXT NOT NULL CHECK(length(basis)=64),
 revision INTEGER NOT NULL CHECK(revision>0),
 updated_utc TEXT NOT NULL,
 title TEXT NOT NULL CHECK(length(title) BETWEEN 1 AND 100),
 snapshot BLOB NOT NULL CHECK(length(snapshot) BETWEEN 1 AND 52428800),
 answers TEXT NOT NULL CHECK(length(answers)<=256),
 PRIMARY KEY (vehicle_id,basis)
) WITHOUT ROWID;
PRAGMA user_version=8;
