import io
import json
import os
from pathlib import Path
import plistlib
import runpy
import sys
import tempfile
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET
import zipfile

import check_windows_package
import release
import submit_windows


class ReleaseTests(unittest.TestCase):
    def test_versions_preserve_store_revision_and_reject_malformed_values(self):
        self.assertEqual(release.version("1.2.34"), "1.2.34")
        for invalid in ["1.0", "1.0.0.1", "1.02.0", "0.1.0", "65536.0.0", "1.0.0;echo test"]:
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                release.version(invalid)

    def test_receipt_rejects_rebuilt_or_different_platform_package(self):
        with tempfile.TemporaryDirectory() as directory:
            package = Path(directory) / "candidate.msixupload"
            package.write_bytes(b"tested package")
            receipt = dict(platform="windows", version="1.0.0", sha256=release.digest(package), run_id="17")
            with patch.dict(os.environ, {"SOURCE_RUN_ID": "17"}):
                release.verify(receipt, package, "windows", "1.0.0")
                with self.assertRaises(ValueError):
                    release.verify(receipt, package, "macos", "1.0.0")
                package.write_bytes(b"different package")
                with self.assertRaises(ValueError):
                    release.verify(receipt, package, "windows", "1.0.0")

    def test_existing_packages_are_explicitly_replaced_without_losing_metadata(self):
        existing = [{"id": "old", "fileName": "old.msixupload", "fileStatus": "Uploaded"}]
        result = submit_windows.replacement_packages(existing, "new.msixupload")
        self.assertEqual(result[0]["id"], "old")
        self.assertEqual(result[0]["fileStatus"], "PendingDelete")
        self.assertEqual(result[1], {"fileName": "new.msixupload", "fileStatus": "PendingUpload"})
        self.assertEqual(existing[0]["fileStatus"], "Uploaded")

    def test_mac_receipt_cannot_select_a_different_app_store_record(self):
        with tempfile.TemporaryDirectory() as directory:
            package = Path(directory) / "candidate.pkg"
            package.write_bytes(b"tested package")
            receipt = dict(platform="macos", version="1.0.0", sha256=release.digest(package),
                           run_id="17", bundle_id="com.example.tested")
            with patch.dict(os.environ, {"SOURCE_RUN_ID": "17", "APPLE_BUNDLE_ID": "com.example.other"}):
                with self.assertRaisesRegex(ValueError, "different App Store"):
                    release.verify(receipt, package, "macos", "1.0.0")

    @patch("subprocess.run")
    @patch("subprocess.check_output")
    def test_mac_package_checks_branding_build_number_and_webview_entitlement(self, check_output, run):
        entitlements = {"com.apple.security.app-sandbox": True,
                        "com.apple.security.device.usb": True}
        check_output.side_effect = lambda command, **kwargs: (
            "x86_64 arm64" if command[0] == "lipo" else plistlib.dumps(entitlements)
        )
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory) / "build"
            contents = root / "SyntaxKeyboard.app" / "Contents"
            (contents / "MacOS").mkdir(parents=True)
            (contents / "MacOS" / "SyntaxKeyboard").write_bytes(b"fixture")
            info_path = contents / "Info.plist"
            info = {"CFBundleExecutable": "SyntaxKeyboard",
                    "CFBundleName": "W909 Keyboard Configurator",
                    "CFBundleDisplayName": "W909 Keyboard Configurator",
                    "CFBundleIdentifier": "com.example.keyboard",
                    "CFBundleShortVersionString": "1.2.3",
                    "CFBundleVersion": "42"}
            info_path.write_bytes(plistlib.dumps(info))
            (root / "publish").mkdir()
            (root / "publish" / "SyntaxKeyboard.pkg").write_bytes(b"package")
            output = Path(directory) / "candidate"
            script = Path(__file__).with_name("check_mac_package.py")
            environment = {"BUNDLE_ID": "com.example.keyboard", "VERSION": "1.2.3",
                           "BUILD_NUMBER": "42", "GITHUB_RUN_NUMBER": "17"}
            with patch.dict(os.environ, environment), patch.object(sys, "argv", [str(script), str(root), str(output)]):
                for key in ("CFBundleName", "CFBundleDisplayName"):
                    with self.subTest(key=key):
                        info_path.write_bytes(plistlib.dumps(info | {key: "Syntax Keyboard Configurator"}))
                        with self.assertRaisesRegex(ValueError, "must match the Mac App Store listing"):
                            runpy.run_path(str(script))
                        self.assertFalse(output.exists())
                info_path.write_bytes(plistlib.dumps(info))
                web_assets = contents / "Resources" / "wwwroot"
                web_assets.mkdir(parents=True)
                wordmark = web_assets / "syntax-wordmark.svg"
                wordmark.touch()
                with self.assertRaisesRegex(ValueError, "must not include the Syntax wordmark"):
                    runpy.run_path(str(script))
                self.assertFalse(output.exists())
                wordmark.unlink()
                for network_client in (None, False):
                    with self.subTest(network_client=network_client):
                        if network_client is not None:
                            entitlements["com.apple.security.network.client"] = network_client
                        with self.assertRaisesRegex(ValueError, "com.apple.security.network.client"):
                            runpy.run_path(str(script))
                        self.assertFalse(output.exists())
                entitlements["com.apple.security.network.client"] = True
                runpy.run_path(str(script))
                self.assertEqual((output / "SyntaxKeyboard.pkg").read_bytes(), b"package")
                with patch.dict(os.environ, {"BUILD_NUMBER": "43"}), self.assertRaisesRegex(ValueError, "identity/version"):
                    runpy.run_path(str(script))


class WindowsPackageTests(unittest.TestCase):
    name = "Syntax Keyboard Configurator"

    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.package = Path(self.directory.name) / "SyntaxKeyboard.msixupload"

    def write_package(self, architecture, display_name, visual_name):
        identity = dict(Name="TestPublisher.SyntaxKeyboard", Publisher="CN=Test Publisher", Version="1.0.0.0")
        manifest = ET.Element("Bundle", xmlns="http://schemas.microsoft.com/appx/2013/bundle")
        ET.SubElement(manifest, "Identity", identity)
        packages = ET.SubElement(manifest, "Packages")
        bundle_bytes = io.BytesIO()
        with zipfile.ZipFile(bundle_bytes, "w") as bundle:
            for arch in ("x64", "arm64"):
                name = display_name if arch == architecture else self.name
                visual = visual_name if arch == architecture else self.name
                app_manifest = ET.Element("Package", {
                    "xmlns": "http://schemas.microsoft.com/appx/manifest/foundation/windows10",
                    "xmlns:uap": "http://schemas.microsoft.com/appx/manifest/uap/windows10",
                })
                ET.SubElement(app_manifest, "Identity", identity, ProcessorArchitecture=arch)
                properties = ET.SubElement(app_manifest, "Properties")
                if name is not None:
                    ET.SubElement(properties, "DisplayName").text = name
                applications = ET.SubElement(app_manifest, "Applications")
                application = ET.SubElement(applications, "Application", Id="App")
                if visual is not None:
                    ET.SubElement(application, "uap:VisualElements", DisplayName=visual)
                app_bytes = io.BytesIO()
                with zipfile.ZipFile(app_bytes, "w") as app:
                    app.writestr("AppxManifest.xml", ET.tostring(app_manifest))
                filename = f"SyntaxKeyboard_{arch}.msix"
                bundle.writestr(filename, app_bytes.getvalue())
                ET.SubElement(packages, "Package", Type="application", Architecture=arch, FileName=filename)
            bundle.writestr("AppxMetadata/AppxBundleManifest.xml", ET.tostring(manifest))
        with zipfile.ZipFile(self.package, "w") as upload:
            upload.writestr("SyntaxKeyboard.msixbundle", bundle_bytes.getvalue())

    def test_reserved_display_name_is_accepted_in_both_architectures(self):
        self.write_package("x64", self.name, self.name)
        check_windows_package.check(self.package, "1.0.0")

    def test_old_or_missing_package_display_name_is_rejected_in_either_architecture(self):
        for arch in ("x64", "arm64"):
            for name in ("Syntax Keyboard", None):
                with self.subTest(architecture=arch, display_name=name):
                    self.write_package(arch, name, self.name)
                    with self.assertRaisesRegex(ValueError, f"{arch} Package/Properties/DisplayName"):
                        check_windows_package.check(self.package, "1.0.0")

    def test_old_or_missing_visual_display_name_is_rejected_in_either_architecture(self):
        for arch in ("x64", "arm64"):
            for name in ("Syntax Keyboard", None):
                with self.subTest(architecture=arch, display_name=name):
                    self.write_package(arch, self.name, name)
                    with self.assertRaisesRegex(ValueError, f"{arch} VisualElements DisplayName"):
                        check_windows_package.check(self.package, "1.0.0")


class WindowsSubmissionTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.package = Path(self.directory.name) / "SyntaxKeyboard.msixupload"
        with zipfile.ZipFile(self.package, "w") as archive:
            archive.writestr("SyntaxKeyboard.msixbundle", b"test bundle")
        self.receipt = Path(self.directory.name) / "release.json"
        self.receipt.write_text(json.dumps(dict(
            platform="windows", sha256=release.digest(self.package),
            application_id="product", flight_id="flight", flight_submission_id="tested",
        )))
        config = dict(STORE_PUBLISHING_ENABLED="true", MICROSOFT_STORE_PRODUCT_ID="product",
                      MICROSOFT_STORE_FLIGHT_ID="flight", PARTNER_CENTER_TENANT_ID="tenant",
                      PARTNER_CENTER_CLIENT_ID="client", PARTNER_CENTER_CLIENT_SECRET="fake-test-value")
        self.environment = patch.dict(os.environ, config)
        self.environment.start()
        self.addCleanup(self.environment.stop)

    @patch("submit_windows.request")
    def test_pending_submission_is_not_deleted_or_replaced(self, request):
        request.side_effect = [{"access_token": "test-token"}, {"pendingFlightSubmission": {"id": "existing"}}]
        with self.assertRaisesRegex(ValueError, "pending submission"):
            submit_windows.submit(self.package, "flight", self.receipt)
        self.assertEqual([call.args[0] for call in request.call_args_list], ["POST", "GET"])

    @patch("submit_windows.request")
    def test_production_is_blocked_until_exact_flight_is_published(self, request):
        request.side_effect = [{"access_token": "test-token"}, {"status": "Certification"}]
        with self.assertRaisesRegex(ValueError, "not Published"):
            submit_windows.submit(self.package, "production", self.receipt)
        self.assertEqual(request.call_count, 2)

    @patch("submit_windows.request")
    def test_existing_production_draft_is_left_untouched(self, request):
        request.side_effect = [
            {"access_token": "test-token"}, {"status": "Published"},
            {"pendingApplicationSubmission": {"id": "existing"}},
        ]
        with self.assertRaisesRegex(ValueError, "pending submission"):
            submit_windows.submit(self.package, "production", self.receipt)
        self.assertEqual([call.args[0] for call in request.call_args_list], ["POST", "GET", "GET"])

    @patch("submit_windows.request")
    def test_flight_preserves_listing_and_records_only_accepted_commit(self, request):
        request.side_effect = [
            {"access_token": "test-token"}, {},
            {"id": "new-flight", "fileUploadUrl": "https://example.invalid/upload",
             "flightPackages": [], "notesForCertification": "Keep these notes"},
            {}, {}, {}, {"status": "CommitStarted"},
        ]
        submit_windows.submit(self.package, "flight", self.receipt)
        update = request.call_args_list[3]
        self.assertEqual(update.args[3]["notesForCertification"], "Keep these notes")
        self.assertEqual(update.args[3]["flightPackages"][0]["fileName"], "SyntaxKeyboard.msixbundle")
        self.assertIn(b"PK", request.call_args_list[4].args[3][:2])
        self.assertEqual(json.loads(self.receipt.read_text())["flight_submission_id"], "new-flight")

    @patch("submit_windows.request")
    def test_uncertain_upload_is_not_retried_or_recorded_as_success(self, request):
        request.side_effect = [
            {"access_token": "test-token"}, {},
            {"id": "new-flight", "fileUploadUrl": "https://example.invalid/upload", "flightPackages": []},
            {}, RuntimeError("unknown delivery"),
        ]
        with self.assertRaisesRegex(RuntimeError, "unknown delivery"):
            submit_windows.submit(self.package, "flight", self.receipt)
        self.assertEqual(request.call_count, 5)
        self.assertEqual(json.loads(self.receipt.read_text())["flight_submission_id"], "tested")

    def test_upload_container_requires_exactly_one_bundle(self):
        with zipfile.ZipFile(self.package, "w") as archive:
            archive.writestr("symbols.appxsym", b"symbols")
        with self.assertRaisesRegex(ValueError, "exactly one"):
            submit_windows.bundle_payload(self.package)


if __name__ == "__main__":
    unittest.main()
