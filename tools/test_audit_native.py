"""Negative controls for offline native evidence. No network, executables or PDBs."""
import unittest
from unittest.mock import patch

from audit_native import pdb_identity, text_objects


class NativeEvidence(unittest.TestCase):
    def test_text_count_excludes_empty_and_non_code_sections(self):
        symbols = (
            "Mod 0001 | \x60obj/third_party/externals/libpng/png.obj\x60\n"
            "Mod 0002 | \x60obj/third_party/externals/zlib/empty.obj\x60\n"
            "Mod 0003 | \x60obj/third_party/externals/wuffs/data.obj\x60\n"
            "SC[.text] | mod = 2, 0001:00, size = 17, summary only\n"
            "Section Contributions\n"
            "SC[.text] | mod = 1, 0001:00, size = 0, data crc = 0\n"
            "SC[.text] | mod = 1, 0001:01, size = 7, data crc = 0\n"
            "SC[.text] | mod = 1, 0001:08, size = 5, data crc = 0\n"
            "SC[.text] | mod = 2, 0001:13, size = 0, data crc = 0\n"
            "SC[.rdata] | mod = 3, 0002:00, size = 9, data crc = 0\n"
        )
        self.assertEqual(text_objects(symbols), {"libpng": 1})
        with self.assertRaises(ValueError):
            text_objects(symbols.split("Section Contributions")[0])

    @patch("audit_native.llvm")
    def test_debug_record_identity(self, read):
        expected = {"guid": "04030201-0605-0807-090A-0B0C0D0E0F10", "age": 1}
        record = "GUID: {" + expected["guid"] + "}\nAge: 1"
        # The same identity as printed by LLVM 18 and by LLVM 21.
        for printed in ("(01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F 10)", "{" + expected["guid"] + "}"):
            read.return_value = "PDBGUID: " + printed + "\nPDBAge: 1"
            pdb_identity("fixture", record, expected)
            for mismatch in (record.replace("Age: 1", "Age: 2"), record.replace("04030201", "04030202")):
                with self.assertRaises(ValueError):
                    pdb_identity("fixture", mismatch, expected)
            with self.assertRaises(ValueError):
                pdb_identity("fixture", record, dict(expected, age=2))
        read.return_value = "PDBAge: 1"
        with self.assertRaises(ValueError):
            pdb_identity("fixture", record, expected)


if __name__ == "__main__":
    unittest.main()
