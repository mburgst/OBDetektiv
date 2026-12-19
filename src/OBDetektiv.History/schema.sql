CREATE TABLE vehicles (
 id TEXT PRIMARY KEY NOT NULL, label TEXT NOT NULL, model TEXT NOT NULL,
 engine TEXT NOT NULL, model_year INTEGER NOT NULL CHECK(model_year BETWEEN 1900 AND 2100),
 transmission TEXT NOT NULL, created_utc TEXT NOT NULL
);
CREATE TABLE entries (
 id TEXT PRIMARY KEY NOT NULL, vehicle_id TEXT NOT NULL REFERENCES vehicles(id) ON DELETE RESTRICT,
 kind TEXT NOT NULL CHECK(kind IN ('telemetry','cruise','faults','maintenance')),
 source TEXT NOT NULL, captured_utc TEXT NOT NULL, added_utc TEXT NOT NULL,
 mileage_km INTEGER CHECK(mileage_km >= 0), title TEXT NOT NULL, payload TEXT NOT NULL
);
CREATE INDEX entries_vehicle_time ON entries(vehicle_id,captured_utc DESC,id);
PRAGMA user_version=1;
