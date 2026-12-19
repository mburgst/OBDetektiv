ALTER TABLE entries RENAME TO entries_v1;

CREATE TABLE entries (
 id TEXT PRIMARY KEY NOT NULL, vehicle_id TEXT NOT NULL REFERENCES vehicles(id) ON DELETE RESTRICT,
 kind TEXT NOT NULL CHECK(kind IN ('telemetry','cruise','faults','maintenance','reference-scan')),
 source TEXT NOT NULL, captured_utc TEXT NOT NULL, added_utc TEXT NOT NULL,
 mileage_km INTEGER CHECK(mileage_km >= 0), title TEXT NOT NULL, payload TEXT NOT NULL
);

INSERT INTO entries (id,vehicle_id,kind,source,captured_utc,added_utc,mileage_km,title,payload)
 SELECT id,vehicle_id,kind,source,captured_utc,added_utc,mileage_km,title,payload FROM entries_v1;
DROP TABLE entries_v1;
CREATE INDEX entries_vehicle_time ON entries(vehicle_id,captured_utc DESC,id);
PRAGMA user_version=2;
