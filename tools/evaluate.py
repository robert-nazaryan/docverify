# runs all samples through the running api and compares the result with samples/expected.json.
# needs the app running with a configured llm key. standard library only.
#
#   python tools/evaluate.py [--host http://localhost:5080] [-v]
#
# prints per file type:
#   field accuracy   - extracted values equal to expected (7 fields per invoice, line items count as one)
#   needs review     - documents the checks sent to a human
#   wrong, not flagged - wrong values in documents that ended as Done, i.e. errors nobody would look at
#   false alarms     - documents sent to review although every value was right

import argparse
import json
import sys
import time
import urllib.request
import uuid
from decimal import Decimal, InvalidOperation
from pathlib import Path

SAMPLES = Path(__file__).resolve().parent.parent / "samples"
FIELDS = ["invoice_number", "date", "vendor", "currency", "total", "tax", "line_items"]
API_FIELDS = {"invoice_number": "invoiceNumber", "date": "date", "vendor": "vendor", "currency": "currency",
              "total": "total", "tax": "tax"}


def upload(host: str, path: Path) -> str:
    boundary = uuid.uuid4().hex
    body = (f"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"{path.name}\"\r\n"
            f"Content-Type: application/octet-stream\r\n\r\n").encode() + path.read_bytes() + f"\r\n--{boundary}--\r\n".encode()
    req = urllib.request.Request(f"{host}/documents", data=body, method="POST",
                                 headers={"Content-Type": f"multipart/form-data; boundary={boundary}"})
    with urllib.request.urlopen(req) as r:
        return json.load(r)["id"]


def get(host: str, url: str) -> dict:
    with urllib.request.urlopen(f"{host}{url}") as r:
        return json.load(r)


def amount(v) -> Decimal | None:
    try:
        return Decimal(str(v))
    except (InvalidOperation, TypeError):
        return None


def is_correct(name: str, expected: dict, invoice: dict | None) -> bool:
    if invoice is None:
        return False
    if name == "line_items":
        got = sorted(amount(i.get("amount")) or Decimal(-1) for i in invoice.get("lineItems") or [])
        return got == sorted(Decimal(i["amount"]) for i in expected["line_items"])

    value = ((invoice.get(API_FIELDS[name]) or {}).get("value") or "").strip()
    if name in ("total", "tax"):
        return amount(value) == Decimal(expected[name])
    return value.casefold() == expected[name].casefold()


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser()
    parser.add_argument("--host", default="http://localhost:5080")
    parser.add_argument("-v", "--verbose", action="store_true")
    args = parser.parse_args()

    expected = json.loads((SAMPLES / "expected.json").read_text(encoding="utf-8"))
    jobs = []
    for inv in expected:
        for kind in ("pdf", "scan"):
            jobs.append((inv, kind, upload(args.host, SAMPLES / inv["files"][kind])))
    print(f"uploaded {len(jobs)} files, waiting for processing...")

    started = time.time()
    while True:
        docs = {id: get(args.host, f"/documents/{id}") for _, _, id in jobs}
        if all(d["status"] not in ("Uploaded", "Processing") for d in docs.values()):
            break
        if time.time() - started > 1200:
            sys.exit("timeout")
        time.sleep(3)
    print(f"done in {time.time() - started:.0f}s\n")

    stats = {k: {"fields": 0, "correct": 0, "docs": 0, "review": 0, "failed": 0, "not_flagged": 0, "false_alarms": 0}
             for k in ("pdf", "scan")}

    for inv, kind, id in jobs:
        s = stats[kind]
        s["docs"] += 1
        doc = docs[id]
        if doc["status"] == "Failed":
            s["failed"] += 1
            s["fields"] += len(FIELDS)
            print(f"{inv['files'][kind]}: FAILED {doc['error']}")
            continue

        result = get(args.host, f"/documents/{id}/result")
        wrong = [f for f in FIELDS if not is_correct(f, inv, result["invoice"])]
        s["fields"] += len(FIELDS)
        s["correct"] += len(FIELDS) - len(wrong)

        if result["status"] == "NeedsReview":
            s["review"] += 1
            if not wrong:
                s["false_alarms"] += 1
        else:
            s["not_flagged"] += len(wrong)

        if args.verbose or (wrong and result["status"] == "Done"):
            print(f"{inv['files'][kind]}: {result['status']}, wrong: {wrong or '-'}")
            for reason in result["reviewReasons"]:
                print(f"    {reason}")

    print()
    print(f"{'':6} {'field accuracy':>16} {'needs review':>13} {'wrong, not flagged':>19} {'false alarms':>13} {'failed':>7}")
    for kind, s in stats.items():
        acc = f"{s['correct']}/{s['fields']} ({100 * s['correct'] / s['fields']:.0f}%)"
        print(f"{kind:6} {acc:>16} {s['review']:>8}/{s['docs']:<4} {s['not_flagged']:>19} {s['false_alarms']:>13} {s['failed']:>7}")


if __name__ == "__main__":
    main()
