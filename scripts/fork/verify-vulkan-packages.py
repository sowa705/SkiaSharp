"""Verify architectures, package payloads and the fork-only dependency graph."""
import hashlib
from pathlib import Path
import struct
import sys
import xml.etree.ElementTree as ET
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[2]
NATIVE = {
    "osx-arm64": ("libSkiaSharp.dylib", "macOS"),
    "win-x64": ("libSkiaSharp.dll", "Win32"),
    "win-arm64": ("libSkiaSharp.dll", "Win32"),
    "linux-x64": ("libSkiaSharp.so", "Linux"),
    "linux-arm64": ("libSkiaSharp.so", "Linux"),
}

def check_native(rid, data):
    if rid.startswith("osx"):
        valid = data[:4] == b"\xcf\xfa\xed\xfe" and struct.unpack_from("<I", data, 4)[0] == 0x100000C
    elif rid.startswith("linux"):
        valid = data[:6] == b"\x7fELF\x02\x01" and struct.unpack_from("<H", data, 18)[0] == (183 if rid.endswith("arm64") else 62)
    else:
        offset = struct.unpack_from("<I", data, 0x3C)[0]
        valid = data[:2] == b"MZ" and data[offset:offset+4] == b"PE\0\0" and struct.unpack_from("<H", data, offset+4)[0] == (0xAA64 if rid.endswith("arm64") else 0x8664)
    if not valid:
        raise RuntimeError(f"Wrong native architecture or file format for {rid}")

native_files = {}
for rid, (filename, _) in NATIVE.items():
    data = (ROOT / "output/fork-native" / rid / filename).read_bytes()
    check_native(rid, data)
    native_files[rid] = data
    print(f"Verified native input: {rid}")
if sys.argv[1:] == ["--native-only"]:
    sys.exit(0)

suffix = sys.argv[1]
ids = {"Sowa705.SkiaSharp", "Sowa705.SkiaSharp.Vulkan.Silk.NET"} | {f"Sowa705.SkiaSharp.NativeAssets.{platform}" for _, platform in NATIVE.values()}
found = {}
for path in (ROOT / "output/nugets-vulkan-fork").glob("*.nupkg"):
    if path.name.endswith(".symbols.nupkg"):
        continue
    with ZipFile(path) as archive:
        root = ET.fromstring(archive.read(next(n for n in archive.namelist() if n.endswith(".nuspec"))))
        ns = {"n": root.tag.split("}")[0][1:]}
        metadata = root.find("n:metadata", ns)
        package_id = metadata.findtext("n:id", namespaces=ns)
        version = metadata.findtext("n:version", namespaces=ns)
        if not version.endswith("-" + suffix) or package_id not in ids or package_id in found:
            raise RuntimeError(f"Unexpected/duplicate/stale package: {path.name}")
        found[package_id] = version
        dependencies = metadata.findall(".//n:dependency", ns)
        dependency_ids = {d.attrib["id"] for d in dependencies}
        for dependency in dependencies:
            dependency_id = dependency.attrib["id"]
            if dependency_id.startswith("SkiaSharp"):
                raise RuntimeError(f"Upstream dependency in {package_id}: {dependency_id}")
            if dependency_id.startswith("Sowa705.") and dependency.attrib["version"] != version:
                raise RuntimeError(f"Mismatched fork dependency in {package_id}")
        if package_id == "Sowa705.SkiaSharp":
            expected = {f"Sowa705.SkiaSharp.NativeAssets.{platform}" for _, platform in NATIVE.values()}
            if not expected <= dependency_ids:
                raise RuntimeError("Core package must depend on all three native packages")
        if package_id.endswith("Vulkan.Silk.NET") and "Sowa705.SkiaSharp" not in dependency_ids:
            raise RuntimeError("Silk.NET adapter must depend on the fork core package")
        names = set(archive.namelist())
        if ".NativeAssets." in package_id:
            expected_paths = set()
            for rid, (filename, platform) in NATIVE.items():
                if not package_id.endswith("." + platform):
                    continue
                entry = f"runtimes/{rid}/native/{filename}"
                expected_paths.add(entry)
                data = archive.read(entry)
                if hashlib.sha256(data).digest() != hashlib.sha256(native_files[rid]).digest():
                    raise RuntimeError(f"Native payload differs from build input: {entry}")
            actual_paths = {n for n in names if n.startswith("runtimes/") and n.endswith((".dll", ".so", ".dylib"))}
            if actual_paths != expected_paths:
                raise RuntimeError(f"Unexpected runtime assets in {package_id}: {actual_paths}")
        else:
            assembly = package_id.removeprefix("Sowa705.")
            for tfm in ("netstandard2.0", "net6.0", "net10.0"):
                if f"lib/{tfm}/{assembly}.dll" not in names or f"lib/{tfm}/{assembly}.xml" not in names:
                    raise RuntimeError(f"Missing managed assembly/documentation: {package_id}/{tfm}")
        print(f"Verified package: {package_id} {version}")
if found.keys() != ids or len(set(found.values())) != 1:
    raise RuntimeError("Expected five packages with the same version")
