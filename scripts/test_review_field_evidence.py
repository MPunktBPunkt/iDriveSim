import json
import unittest

from review_field_evidence import LEDGER, review


class EvidenceReviewTests(unittest.TestCase):
    def test_review_does_not_rewrite_or_echo_observations(self):
        data = LEDGER.read_bytes()
        ledger = json.loads(data)
        sample = dict(claimId="F20-BCL-002", evidenceClass="CAR_MEASURED", scopeReviewed=True,
                      sourceSession="FIELD_B3_GATEB_20261121T112446Z",
                      observedValue={"huMaxObserved": 5306, "phoneFragment": 4000})
        report = review(ledger, [
            sample, dict(sample, sourceSession="another"),
            dict(sample, observedValue={"phoneFragment": 4000}),
            dict(sample, observedValue={"phoneFragment": 4200}),
            dict(sample, observedValue={"additional": 123}),
            dict(sample, claimId="F20-WD-002", observedValue=42)])
        self.assertEqual(["MATCH", "SUPPORT", "SUPPORT", "CONTRADICT", "EXTEND", "EXTEND"],
                         [row["result"] for row in report])
        self.assertTrue(all(set(row) == {"claimId", "result", "manualReviewRequired"} for row in report))
        self.assertEqual(json.loads(data), ledger)
        self.assertEqual(data, LEDGER.read_bytes())
        for change in ({"scopeReviewed": False}, {"claimId": "missing"}, {"evidenceClass": "LAB_MEASURED"}):
            with self.assertRaises(ValueError):
                review(ledger, [dict(sample, **change)])
