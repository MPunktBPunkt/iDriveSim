import json
import unittest

from normalize_f20_trace import normalize


class TracePrivacyTests(unittest.TestCase):
    def test_only_protocol_shape_leaves_the_session(self):
        event = dict(timestamp="2026-12-16T00:00:00Z", direction="PHONE_TO_HU",
                     name="sas_login", rawHex="private", semantic={
                         "challengeHex": "private", "signature": "private",
                         "position": "private", "vin": "private"})
        self.assertEqual(list(normalize([event], set())), [
            dict(direction="PHONE_TO_HU", method="sas_login", ms=0)])
        event.update(name="cds_onPropertyChangedEvent", direction="HU_TO_PHONE")
        event["semantic"].update(propertyName="sample", ident="1", outcome="RESPONSE",
                                 propertyValue='{"text":"private"}')
        self.assertNotIn("private", json.dumps(list(normalize([event], {"sample"}))))
        with self.assertRaises(ValueError):
            list(normalize([event], set()))

    def test_unreviewed_exception_is_not_exported(self):
        event = dict(timestamp="2026-12-16T00:00:00Z", direction="HU_TO_PHONE",
                     name="_result_rhmi_setResource", semantic={"exceptionText": "private"})
        with self.assertRaises(ValueError):
            list(normalize([event], set()))
