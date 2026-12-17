"""Compare manually scoped, sanitized observations with ledger claims. JSON report on stdout only."""
import argparse
import json
from pathlib import Path

LEDGER = Path(__file__).resolve().parents[1] / "fixtures/evidence/f20-field-evidence.json"


def compare(expected, observed):
    """Compare matching fields only. Lists are ordered observations, not sets."""
    if expected is None:
        return "EXTEND"
    if isinstance(expected, dict) and isinstance(observed, dict):
        if not observed:
            raise ValueError("No observations")
        results = {compare(expected.get(key), value) for key, value in observed.items()}
        if "CONTRADICT" in results:
            return "CONTRADICT"
        if "EXTEND" in results:
            return "EXTEND"
        return "MATCH" if expected.keys() == observed.keys() and results == {"MATCH"} else "SUPPORT"
    return "MATCH" if json.dumps(expected, sort_keys=True) == json.dumps(observed, sort_keys=True) else "CONTRADICT"


def review(ledger, observations):
    claims = ledger["claims"]
    history = {old for claim in claims for old in claim["supersedes"]}
    active = {c["claimId"]: c for c in claims if c["claimId"] not in history}
    if not isinstance(observations, list) or not observations:
        raise ValueError("Expected a non-empty observation list")
    report = []
    for row in observations:
        claim = active.get(row["claimId"])
        if not claim or row["evidenceClass"] != "CAR_MEASURED" or not row["sourceSession"]:
            raise ValueError("Active claim and field provenance required")
        if row["observedValue"] is None or row.get("scopeReviewed") is not True:
            raise ValueError("Review scope, units and measurement conditions before comparing")
        result = compare(claim["observedValue"], row["observedValue"])
        if result == "MATCH" and row["sourceSession"] not in claim["sourceSession"]:
            result = "SUPPORT"
        report.append({"claimId": claim["claimId"], "result": result, "manualReviewRequired": True})
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("observations", type=Path)
    args = parser.parse_args()
    try:
        print(json.dumps(review(json.loads(LEDGER.read_bytes()), json.loads(args.observations.read_bytes())), indent=2))
    except (ValueError, KeyError, TypeError, AttributeError, OSError):
        parser.error("Check observation schema, scope, source and active claim IDs; no update performed.")
