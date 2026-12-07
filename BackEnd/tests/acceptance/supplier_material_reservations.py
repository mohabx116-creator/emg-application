"""Focused HTTP contract checks for PRO-07.1-D.

The script is intentionally fixture-neutral: the disposable acceptance harness
provides an authenticated session, supplier and project. It verifies the
reservation API shape and the invariants that funding is distinct from delivery.
Set EMG_RESERVATION_BASE_URL, EMG_RESERVATION_SUPPLIER_ID, and
EMG_RESERVATION_PROJECT_ID when running against the QA API.
"""
import os
import requests

base = os.environ.get("EMG_RESERVATION_BASE_URL")
supplier = os.environ.get("EMG_RESERVATION_SUPPLIER_ID")
project = os.environ.get("EMG_RESERVATION_PROJECT_ID")
if not (base and supplier and project):
    raise SystemExit("fixture-gated: set EMG_RESERVATION_BASE_URL, EMG_RESERVATION_SUPPLIER_ID and EMG_RESERVATION_PROJECT_ID")

s = requests.Session()
reservation = s.post(f"{base}/api/suppliers/{supplier}/reservations", json={
    "projectId": int(project), "currency": "EGP", "mode": "fixed-quantity",
    "reservationNumber": "QA-RES-001", "materialName": "QA material", "unit": "unit",
    "fundedAmount": 1000, "reservedQuantity": 10, "fixedUnitPrice": 100,
    "paymentSource": "مكتب"
})
assert reservation.status_code in (200, 201), reservation.text
body = reservation.json()
assert body["remainingFundedAmount"] == 1000
rid = body["id"]
delivery = s.post(f"{base}/api/suppliers/{supplier}/reservations/{rid}/deliveries", json={
    "quantity": 4, "unitPrice": 100, "amount": 400, "reference": "QA-DEL-001"
})
assert delivery.status_code in (200, 201), delivery.text
assert delivery.json()["remainingFundedAmount"] == 600
duplicate = s.post(f"{base}/api/suppliers/{supplier}/reservations/{rid}/deliveries", json={
    "quantity": 7, "unitPrice": 100, "amount": 700, "reference": "QA-DEL-002"
})
assert duplicate.status_code == 409, duplicate.text
print("supplier material reservation focused contract: PASS")
