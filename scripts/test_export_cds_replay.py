import json
import unittest
from datetime import datetime, timezone

import export_cds_replay as replay
import import_idrivelab_cds_catalog as cds


class ReplayTests(unittest.TestCase):
    def test_only_reviewed_tracks_and_relative_offsets(self):
        speeds = set()
        for session, count in (("075256", 237), ("080626", 20)):
            data = (cds.OUTPUT.parent / f"replay-{session}.jsonl").read_bytes()
            rows = [json.loads(line) for line in data.splitlines()]
            self.assertEqual(count, len(rows))
            self.assertEqual(0, rows[0]["us"])
            self.assertEqual(rows, sorted(rows, key=lambda row: row["us"]))
            for row in rows:
                self.assertEqual({"us", "property", "value"}, set(row))
                name, value = row["property"], row["value"]
                self.assertIn(name, replay.TRACKS)
                self.assertTrue(cds.safe_measurement(name, value))
                self.assertNotIn("error", value)
                if name == "driving.speedActual":
                    speeds.add(cds.compact(value))
        self.assertEqual(110, len(speeds))

    def test_reject_text_extra_keys_and_ambiguous_order(self):
        now = datetime.now(timezone.utc)
        for value in ({"speedActual": "text"}, {"speedActual": 1, "extra": 1}, {"error": 401}):
            with self.assertRaises(ValueError):
                replay.timeline("test", {"driving.speedActual": [cds.Response("test", now, 1, value)]})
        sample = cds.Response("test", now, 1, {"speedActual": 1})
        with self.assertRaises(ValueError):
            replay.timeline("test", {"driving.speedActual": [sample, sample]})

    @unittest.skipUnless(cds.EXAMPLES.is_dir(), "Requires sibling iDriveLab checkout")
    def test_reproducible_from_observed_sessions(self):
        catalog = cds.load_catalog(cds.EXAMPLES / "cds-property-catalog.json")
        responses = cds.read_responses(cds.EXAMPLES, catalog)
        for session in cds.SESSIONS:
            expected = (cds.OUTPUT.parent / f"replay-{session[-6:]}.jsonl").read_bytes()
            self.assertTrue(expected == replay.render(replay.timeline(session, responses)))
