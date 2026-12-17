"""Run with python -B scripts/test_import_idrivelab_cds_catalog.py."""
import json
import unittest
from collections import Counter
from datetime import datetime, timedelta, timezone
from unittest.mock import Mock

import import_idrivelab_cds_catalog as cds


class FixtureTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.props = json.loads(cds.OUTPUT.read_bytes())["properties"]

    def test_complete_catalog(self):
        self.assertEqual(264, len(self.props))
        self.assertEqual(264, len({p["ident"] for p in self.props.values()}))
        self.assertNotIn("vehicle.VIN", self.props)
        self.assertEqual(
            {"OPEN": 84, "VALUE": 117, "SENTINEL": 25, "ERROR": 36, "EMPTY": 2},
            Counter(p["valueClass"] for p in self.props.values()),
        )
        for name, p in self.props.items():
            with self.subTest(name=name):
                self.assertRegex(p["ident"], r"^[1-9][0-9]*$")
                self.assertIn("meaning", p)
                self.assertTrue(p["sourceContext"])
                value = json.loads(p["propertyValue"])
                if p["valueClass"] == "OPEN":
                    self.assertEqual("CATALOG_ONLY", p["evidence"])
                    self.assertEqual("SYNTHETIC_OPEN", p["modeling"])
                    self.assertEqual("UNOBSERVED", p["constancy"])
                    self.assertIsNone(p["sourceSession"])
                    self.assertEqual({}, p["responseCounts"])
                else:
                    self.assertEqual("OBSERVED_RESPONSE", p["evidence"])
                    self.assertIn(p["sourceSession"], p["responseCounts"])
                if p["modeling"].startswith("SYNTHETIC_"):
                    self.assertEqual({"redacted": True} if p["valueClass"] == "VALUE" else {}, value)
                elif p["valueClass"] == "EMPTY":
                    self.assertEqual("", value)
                else:
                    self.assertTrue(cds.safe_measurement(name, value))

    def test_typed_wire_json_including_nested_error_and_sentinel(self):
        def value(name):
            return json.loads(self.props[name]["propertyValue"])

        self.assertEqual({"RPMSpeed": 830}, value("engine.RPMSpeed"))
        self.assertEqual({"torque": -1}, value("engine.torque"))
        self.assertIsInstance(value("sensors.SOCBatteryHybrid")["SOCBatteryHybrid"], float)
        self.assertEqual({"laneBoundaries": {}}, value("driving.laneBoundaries"))
        self.assertEqual(0, value("driving.steeringWheel")["steeringWheel"]["error"])
        self.assertEqual("ERROR", self.props["driving.steeringWheel"]["valueClass"])
        self.assertEqual(
            {400: 4, 401: 31},
            Counter(value(n)["error"] for n in self.props if isinstance(value(n), dict) and "error" in value(n)),
        )

    def test_session_scope_and_full_values_before_redaction(self):
        early, late = cds.SESSIONS
        self.assertEqual(early, self.props["vehicle.language"]["sourceSession"])
        speed = self.props["driving.speedActual"]
        self.assertEqual(late, speed["sourceSession"])
        self.assertEqual({early: 232, late: 2}, speed["responseCounts"])
        self.assertEqual(110, speed["distinctValues"])
        redacted = self.props["entertainment.md.coverArt"]
        self.assertEqual("SYNTHETIC_REDACTED", redacted["modeling"])
        self.assertEqual("DIFFERENT_VALUES_OBSERVED", redacted["constancy"])
        self.assertEqual(6, redacted["distinctValues"])
        self.assertEqual("ONE_INSTANT_ONLY", self.props["controls.windowDriverFront"]["constancy"])
        self.assertEqual(711, sum(sum(p["responseCounts"].values()) for p in self.props.values()))

    @unittest.skipUnless(cds.EXAMPLES.is_dir(), "Requires sibling iDriveLab checkout")
    def test_reproducible_and_matches_public_catalog(self):
        self.assertEqual(cds.OUTPUT.read_bytes(), cds.render(cds.build_profile(cds.EXAMPLES)))
        catalog = cds.load_catalog(cds.EXAMPLES / "cds-property-catalog.json")
        self.assertEqual(set(catalog), set(self.props))
        for name, row in catalog.items():
            with self.subTest(name=name):
                p = self.props[name]
                self.assertEqual(row["ident"], p["ident"])
                self.assertEqual(row["measuredClass"], p["valueClass"])
                self.assertEqual(row["measuredSource"], p["sourceSession"])
                example = row["measuredExample"]
                if example in ("OPEN", "[redigiert]"):
                    self.assertEqual('{"redacted":true}' if p["valueClass"] == "VALUE" else "{}", p["propertyValue"])
                elif example:
                    self.assertEqual(example, p["propertyValue"])


class ImportTests(unittest.TestCase):
    def test_compare_entire_typed_objects_and_not_events_as_independent_samples(self):
        when = datetime(2026, 12, 16, tzinfo=timezone.utc)

        def sample(value, offset=0):
            return cds.Response("sample", when + timedelta(seconds=offset), 1, value)

        prefix = "x" * 600
        a = sample({"a": [prefix, 1], "b": 3})
        b = sample({"b": 3, "a": [prefix, 1]})
        c = sample(b.value, 1)
        self.assertEqual("ONE_INSTANT_ONLY", cds.observations([a, b])["constancy"])
        self.assertEqual("UNCHANGED_IN_SAMPLE", cds.observations([a, c])["constancy"])
        for change in (True, 2, "1"):
            d = sample({"b": 3, "a": [prefix, change]}, 2)
            self.assertEqual("DIFFERENT_VALUES_OBSERVED", cds.observations([a, d])["constancy"])

    def test_reject_unknown_metadata_and_ident_changes(self):
        path = Mock()
        row = {"propertyName": "not.reviewed", "ident": "1"}
        path.read_text.return_value = json.dumps({
            "schema": "idrive-lab-cds-catalog", "version": 1, "properties": [row] * 264,
        })
        with self.assertRaisesRegex(ValueError, "Unexpected Kit"):
            cds.load_catalog(path)

    def test_synthetic_fallback_never_forwards_sensitive_fields(self):
        for name, value in [
            ("communication.contactList", {"contactList": 12}),
            ("navigation.GPSPosition", {"GPSPosition": {"latitude": 1}}),
            ("driving.odometer", {"odometer": 123}),
            ("engine.info", {"info": {"serial": 1}}),
            ("engine.RPMSpeed", {"RPMSpeed": "untrusted"}),
            ("engine.RPMSpeed", {"RPMSpeed": 7, "token": 1}),
            ("sensors.fuel", {"fuel": {"range": 1, "reserve": 0, "tanklevel": {"id": 2}}}),
            ("api.carcloud", {"error": 400, "detail": "untrusted"}),
            ("vehicle.VIN", {"VIN": 1}),
        ]:
            with self.subTest(name=name):
                self.assertEqual(("SYNTHETIC_UNSAFE", "{}"), cds.model(name, "VALUE", json.dumps(value), None))
        self.assertEqual(("SYNTHETIC_UNSAFE", "{}"), cds.model("engine.info", "VALUE", "{...", None))
        self.assertEqual(("SYNTHETIC_OPEN", "{}"), cds.model("vehicle.time", "OPEN", "123", None))


if __name__ == "__main__":
    unittest.main()
