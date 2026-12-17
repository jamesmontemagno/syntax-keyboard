"""Validate the signed Mac payload's architecture, identity, branding and sandbox."""
import json
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
import sys

root, output = map(Path, sys.argv[1:])
packages = list(root.glob("**/publish/*.pkg"))
apps = []
for candidate in root.glob("**/*.app"):
    with (candidate / "Contents" / "Info.plist").open("rb") as stream:
        executable = plistlib.load(stream)["CFBundleExecutable"]
    binary = candidate / "Contents" / "MacOS" / executable
    architectures = subprocess.check_output(["lipo", "-archs", str(binary)], text=True).split()
    if set(architectures) == {"x86_64", "arm64"}:
        apps.append(candidate)
if len(packages) != 1 or len(apps) != 1:
    raise ValueError("Expected one published .pkg and one universal .app; inspect the publish/build directories.")
app = apps[0]
with (app / "Contents" / "Info.plist").open("rb") as stream:
    info = plistlib.load(stream)
if (
    info["CFBundleIdentifier"] != os.environ["BUNDLE_ID"]
    or info["CFBundleShortVersionString"] != os.environ["VERSION"]
    or info["CFBundleVersion"] != os.environ["BUILD_NUMBER"]
):
    raise ValueError("The signed app identity/version does not match the candidate.")
listing = Path(__file__).resolve().parents[2] / "store" / "listing.en-US.json"
display_name = json.loads(listing.read_text(encoding="utf-8"))["macosListing"]["name"]
if info.get("CFBundleName") != display_name or info.get("CFBundleDisplayName") != display_name:
    raise ValueError(f"CFBundleName and CFBundleDisplayName must match the Mac App Store listing: {display_name}.")
if next(app.rglob("syntax-wordmark.svg"), None) is not None:
    raise ValueError("The Mac bundle must not include the Syntax wordmark.")
subprocess.run(["codesign", "--verify", "--deep", "--strict", str(app)], check=True)
subprocess.run(["pkgutil", "--check-signature", str(packages[0])], check=True)
entitlements = subprocess.check_output(["codesign", "-d", "--entitlements", ":-", str(app)])
values = plistlib.loads(entitlements)
if not values.get("com.apple.security.app-sandbox") or not values.get("com.apple.security.device.usb"):
    raise ValueError("The signed app must retain both App Sandbox and USB entitlements.")
if not values.get("com.apple.security.network.client"):
    raise ValueError("The signed app needs com.apple.security.network.client or WKWebView renders a blank page under App Sandbox.")
if values.get("get-task-allow") or values.get("com.apple.security.cs.disable-library-validation"):
    raise ValueError("Development or disabled-library-validation entitlement found in Store payload.")
output.mkdir(parents=True, exist_ok=True)
shutil.copyfile(packages[0], output / "SyntaxKeyboard.pkg")
