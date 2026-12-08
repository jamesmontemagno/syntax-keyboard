import argparse
import io
from pathlib import Path
import xml.etree.ElementTree as ET
import zipfile

from submit_windows import bundle_payload


def check(package, version):
    _, payload = bundle_payload(package)
    with zipfile.ZipFile(io.BytesIO(payload)) as bundle:
        manifest = ET.fromstring(bundle.read("AppxMetadata/AppxBundleManifest.xml"))
        identity = next(node for node in manifest if node.tag.endswith("Identity"))
        if identity.get("Version") != f"{version}.0":
            raise ValueError("Bundle version must match the release, with Store-reserved revision 0.")
        packages = [
            node for node in manifest.iter()
            if node.tag.endswith("Package") and node.get("Type") == "application"
        ]
        if {node.get("Architecture") for node in packages} != {"x64", "arm64"} or len(packages) != 2:
            raise ValueError("The Store bundle must contain exactly one x64 and one ARM64 application.")
        for node in packages:
            with zipfile.ZipFile(io.BytesIO(bundle.read(node.attrib["FileName"]))) as app:
                app_manifest = ET.fromstring(app.read("AppxManifest.xml"))
                app_identity = next(item for item in app_manifest if item.tag.endswith("Identity"))
                if any(app_identity.get(key) != identity.get(key) for key in ["Name", "Publisher", "Version"]):
                    raise ValueError("An application package does not match the bundle identity.")
                if app_identity.get("ProcessorArchitecture") != node.attrib["Architecture"]:
                    raise ValueError("An application package has the wrong native architecture.")
    print("Verified Store version, consistent identities, and actual x64 / ARM64 application payloads.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("package", type=Path)
    parser.add_argument("--version", required=True)
    args = parser.parse_args()
    check(args.package, args.version)
