"""Submit MSIX packages without replacing listings or deleting pending submissions."""
import argparse
import json
import os
from pathlib import Path
import tempfile
import urllib.error
import urllib.parse
import urllib.request
import zipfile

from release import digest

API = "https://manage.devcenter.microsoft.com/v1.0/my/applications"


def request(method, url, headers=None, data=None):
    payload = data
    headers = dict(headers or {})
    if isinstance(data, dict):
        payload = json.dumps(data).encode()
        headers["Content-Type"] = "application/json"
    try:
        with urllib.request.urlopen(
            urllib.request.Request(url, data=payload, headers=headers, method=method),
            timeout=120,
        ) as response:
            body = response.read()
            return json.loads(body) if body else {}
    except urllib.error.HTTPError as error:
        # A failed upload URL can contain a SAS credential. Never log the URL.
        raise RuntimeError(
            f"Store request failed: HTTP {error.code}. Check Partner Center; "
            "no request was retried and no pending submission was deleted."
        ) from None
    except urllib.error.URLError:
        raise RuntimeError(
            "Store request failed at the network layer. Delivery may be uncertain; "
            "inspect Partner Center before retrying."
        ) from None


def replacement_packages(existing, filename):
    retained = [dict(package, fileStatus="PendingDelete") for package in existing]
    return retained + [{"fileName": filename, "fileStatus": "PendingUpload"}]


def bundle_payload(package):
    with zipfile.ZipFile(package) as upload:
        bundles = [item for item in upload.namelist() if item.lower().endswith((".msixbundle", ".appxbundle"))]
        if len(bundles) != 1:
            raise ValueError("The Store upload container must contain exactly one MSIX/AppX bundle.")
        name = bundles[0]
        return name.rsplit("/", 1)[-1], upload.read(name)


def submit(package, stage, receipt_path):
    required = [
        "MICROSOFT_STORE_PRODUCT_ID", "MICROSOFT_STORE_FLIGHT_ID",
        "PARTNER_CENTER_TENANT_ID", "PARTNER_CENTER_CLIENT_ID", "PARTNER_CENTER_CLIENT_SECRET",
    ]
    missing = [key for key in required if not os.environ.get(key)]
    if missing:
        raise ValueError("Missing publishing configuration: " + ", ".join(missing))
    if os.environ.get("STORE_PUBLISHING_ENABLED") != "true":
        raise ValueError("STORE_PUBLISHING_ENABLED must explicitly be true.")
    receipt = json.loads(receipt_path.read_text(encoding="utf-8"))
    if receipt["platform"] != "windows" or receipt["sha256"] != digest(package):
        raise ValueError("Package does not match its Windows release receipt.")
    bundle_name, bundle = bundle_payload(package)
    app_id = urllib.parse.quote(os.environ["MICROSOFT_STORE_PRODUCT_ID"], safe="")
    flight_id = urllib.parse.quote(os.environ["MICROSOFT_STORE_FLIGHT_ID"], safe="")
    token = request(
        "POST",
        f"https://login.microsoftonline.com/{urllib.parse.quote(os.environ['PARTNER_CENTER_TENANT_ID'], safe='')}/oauth2/token",
        {"Content-Type": "application/x-www-form-urlencoded"},
        urllib.parse.urlencode({
            "grant_type": "client_credentials",
            "client_id": os.environ["PARTNER_CENTER_CLIENT_ID"],
            "client_secret": os.environ["PARTNER_CENTER_CLIENT_SECRET"],
            "resource": "https://manage.devcenter.microsoft.com",
        }).encode(),
    )["access_token"]
    if os.environ.get("GITHUB_ACTIONS"):
        print(f"::add-mask::{token}")
    headers = {"Authorization": f"Bearer {token}"}
    app_url = f"{API}/{app_id}"
    flight_url = f"{app_url}/flights/{flight_id}"
    if stage == "production":
        if receipt.get("flight_id") != os.environ["MICROSOFT_STORE_FLIGHT_ID"]:
            raise ValueError("This package was not staged to the configured Internal Testing flight.")
        if receipt.get("application_id") != os.environ["MICROSOFT_STORE_PRODUCT_ID"]:
            raise ValueError("The staged receipt belongs to a different Store application.")
        status = request(
            "GET", f"{flight_url}/submissions/{receipt['flight_submission_id']}/status", headers
        )
        if status["status"] != "Published":
            raise ValueError(f"Internal flight is not Published (status: {status['status']}).")
    base = flight_url if stage == "flight" else app_url
    resource = request("GET", base, headers)
    pending = "pendingFlightSubmission" if stage == "flight" else "pendingApplicationSubmission"
    if resource.get(pending):
        raise ValueError("A pending submission exists. Resolve it in Partner Center; it will not be deleted.")
    submission = request("POST", f"{base}/submissions", headers)
    submission_id = submission["id"]
    print(f"Created {stage} submission {submission_id}. Inspect it before retrying on any later failure.")
    field = "flightPackages" if stage == "flight" else "applicationPackages"
    submission[field] = replacement_packages(submission.get(field, []), bundle_name)
    submission["targetPublishMode"] = "Immediate"
    upload_url = submission["fileUploadUrl"]
    if os.environ.get("GITHUB_ACTIONS"):
        print(f"::add-mask::{upload_url}")
    request("PUT", f"{base}/submissions/{submission_id}", headers, submission)
    with tempfile.TemporaryDirectory(prefix="syntax-store-") as directory:
        archive = Path(directory) / "upload.zip"
        with zipfile.ZipFile(archive, "w", zipfile.ZIP_STORED) as output:
            output.writestr(bundle_name, bundle)
        request("PUT", upload_url, {
            "x-ms-blob-type": "BlockBlob", "x-ms-version": "2023-11-03",
            "Content-Type": "application/zip",
        }, archive.read_bytes())
    request("POST", f"{base}/submissions/{submission_id}/commit", headers)
    # Commit acceptance is not publication. Promotion checks the flight status separately.
    status = request("GET", f"{base}/submissions/{submission_id}/status", headers)
    if status["status"] in {
        "CommitFailed", "PreProcessingFailed", "CertificationFailed", "PublishFailed", "ReleaseFailed",
    }:
        raise RuntimeError(f"Store submission failed: {status['status']}. Inspect Partner Center.")
    print(f"Commit accepted; current status: {status['status']}. This is not a certification result.")
    if stage == "flight":
        receipt.update(
            application_id=os.environ["MICROSOFT_STORE_PRODUCT_ID"],
            flight_id=os.environ["MICROSOFT_STORE_FLIGHT_ID"],
            flight_submission_id=submission_id,
        )
        receipt_path.write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--package", type=Path, required=True)
    parser.add_argument("--receipt", type=Path, required=True)
    parser.add_argument("--stage", choices=["flight", "production"], required=True)
    args = parser.parse_args()
    submit(args.package, args.stage, args.receipt)
