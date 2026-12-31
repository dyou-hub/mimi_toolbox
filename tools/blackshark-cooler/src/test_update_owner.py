import json
import os
import tempfile
import unittest
from pathlib import Path
import update_owner


@unittest.skipUnless(os.name == "nt", "Windows process creation time")
class UpdateOwnerTests(unittest.TestCase):
    def test_owner_record_matches_process_and_is_removed(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            update_owner.write_owner(root)
            record = json.loads((root / "gui-process.json").read_text(encoding="utf8"))
            self.assertEqual(record["pid"], os.getpid())
            self.assertEqual(record["createdFileTime"], update_owner.creation_filetime())
            update_owner.clear_owner(root)
            self.assertFalse((root / "gui-process.json").exists())

    def test_does_not_remove_another_process_record(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            record = root / "gui-process.json"
            record.write_text(json.dumps({"pid": os.getpid() + 1}), encoding="utf8")
            update_owner.clear_owner(root)
            self.assertTrue(record.exists())
