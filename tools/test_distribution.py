"""Regression tests for the history review and the distribution inventory."""
import copy
import unittest
from pathlib import Path

from check_source_history import findings, PRIVATE_FILE
from distribution_sbom import validate


class HistoryTests(unittest.TestCase):
    def test_synthetic_exception_is_local(self):
        vin = b"WVWZZZ1K" + b"Z6W000001"
        test = b"tests/OBDetektiv.Checks/DossierChecks.cs"
        self.assertFalse(list(findings(vin, test)))
        self.assertIn("VIN-like string", findings(vin, b"example.txt"))
        self.assertIn("VIN-like string", findings(vin + b" " + vin[:-1] + b"2", test))

    def test_visit_masking_fixture_is_limited_to_one_declaration(self):
        path = "tests/OBDetektiv.Checks/VisitVersionChecks.cs"
        source = (Path(__file__).resolve().parents[1] / path).read_bytes()
        declaration, = (line.strip() for line in source.splitlines() if b"const string vin =" in line)
        value = declaration.split(b'"')[1]
        self.assertFalse(list(findings(source, path.encode())))
        self.assertIn("VIN-like string", findings(declaration, b"example.txt"))
        for data in (value, declaration + b"\n" + declaration, declaration + b"\n" + value,
                     declaration.replace(value, value[:-1] + b"9"), declaration.replace(b"vin", b"other")):
            self.assertIn("VIN-like string", findings(data, path.encode()))

    def test_private_data(self):
        for path in (b"act.db", b"v/vehicle.db-wal", b"raw/a.autodiag-case.json", b"x/backupS/f", b".env.local"):
            self.assertRegex(path, PRIVATE_FILE)
        for data in (b"MZ", b"SQLite format 3\0", b"PK\x03\x04", b"ghp_" + b"A" * 36,
                     b"version https://git-lfs.github.com/spec/v1", ("C:" + "/Users/" + "Example/log").encode("utf-16le")):
            self.assertTrue(list(findings(data)))
        self.assertFalse(list(findings(b"plain public documentation")))


class DistributionTests(unittest.TestCase):
    def setUp(self):
        self.hashes = {"NOTICE": "a" * 64}
        self.bom = {"metadata": {"component": {"bom-ref": "app"}},
                    "components": [{"type": "file", "name": "NOTICE", "bom-ref": "file:NOTICE",
                                    "hashes": [{"alg": "SHA-256", "content": "a" * 64}]},
                                   {"type": "library", "name": "lib", "bom-ref": "lib"}],
                    "dependencies": [{"ref": "app", "dependsOn": ["lib"]}, {"ref": "lib", "dependsOn": []}]}

    def test_hash_and_inventory(self):
        validate(self.bom, self.hashes)
        for hashes in ({}, {"NOTICE": "b" * 64}, {**self.hashes, "extra": "c" * 64}):
            with self.assertRaises(ValueError):
                validate(self.bom, hashes)

    def test_graph(self):
        for mutate in (lambda b: b["components"].append(b["components"][0]),
                       lambda b: b["dependencies"].pop(),
                       lambda b: b["dependencies"].append(b["dependencies"][0]),
                       lambda b: b["dependencies"][0]["dependsOn"].append("ghost"),
                       lambda b: b["components"][0].update(properties=[
                           {"name": "obdetektiv:nuget-component", "value": "ghost"}])):
            bom = copy.deepcopy(self.bom)
            mutate(bom)
            with self.assertRaises(ValueError):
                validate(bom, self.hashes)


if __name__ == "__main__":
    unittest.main()
