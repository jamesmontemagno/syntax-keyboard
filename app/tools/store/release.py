"""Release receipts bind promotion to the exact internally tested package."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re


def version(value):
    if not re.fullmatch(r"[1-9]\d*\.\d+\.\d+", value):
        raise ValueError("Use a three-part release version, for example 1.0.0.")
    if any(int(part) > 65535 for part in value.split(".")):
        raise ValueError("MSIX version components must not exceed 65535.")
    if any(str(int(part)) != part for part in value.split(".")):
        raise ValueError("Version components must not have leading zeroes.")
    return value


def digest(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def verify(receipt, package, platform, expected_version):
    if receipt["platform"] != platform or receipt["version"] != version(expected_version):
        raise ValueError("The receipt platform/version does not match this promotion.")
    if receipt["sha256"] != digest(package):
        raise ValueError("The package differs from the internally tested artifact.")
    if receipt["run_id"] != os.environ["SOURCE_RUN_ID"]:
        raise ValueError("The receipt belongs to a different workflow run.")
    if platform == "macos" and receipt["bundle_id"] != os.environ["APPLE_BUNDLE_ID"]:
        raise ValueError("The tested build belongs to a different App Store Connect application.")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("command", choices=["version", "create", "verify"])
    parser.add_argument("--version", required=True, type=version)
    parser.add_argument("--platform", choices=["windows", "macos"])
    parser.add_argument("--package", type=Path)
    parser.add_argument("--receipt", type=Path)
    args = parser.parse_args()
    if args.command == "version":
        print(args.version)
        return
    if not all([args.platform, args.package, args.receipt]):
        parser.error("--platform, --package and --receipt are required")
    if args.command == "verify":
        receipt = json.loads(args.receipt.read_text(encoding="utf-8"))
        verify(receipt, args.package, args.platform, args.version)
        return
    receipt = dict(
        platform=args.platform, version=args.version, sha256=digest(args.package),
        run_id=os.environ["GITHUB_RUN_ID"], commit=os.environ["GITHUB_SHA"],
        build_number=os.environ["GITHUB_RUN_NUMBER"],
    )
    if args.platform == "macos":
        receipt["bundle_id"] = os.environ["BUNDLE_ID"]
    args.receipt.write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
