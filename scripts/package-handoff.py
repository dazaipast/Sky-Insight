"""Package the current source + approved release, without user data or build caches.

Run from any directory: python scripts/package-handoff.py --date 2026-11-28
Uses Python standard library only. Does not rebuild or launch the application.
"""
import argparse
import hashlib
import json
import shutil
import xml.etree.ElementTree as ET
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZIP_STORED, ZipFile


def digest_file(path):
    with path.open("rb") as source:
        return digest_stream(source)


def digest_stream(source):
    digest = hashlib.sha256()
    for block in iter(lambda: source.read(1024 * 1024), b""):
        digest.update(block)
    return digest.hexdigest().upper()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--date", required=True, help="Handoff date YYYY-MM-DD")
    args = parser.parse_args()
    import datetime
    datetime.date.fromisoformat(args.date)
    root = Path(__file__).resolve().parent.parent
    version = ET.parse(root / "src/SkyInsight/SkyInsight.csproj").findtext("PropertyGroup/Version")
    if not version or any(not part.isdigit() for part in version.split(".")):
        raise ValueError("Invalid project version")
    published = root / "dist" / ("SkyInsight-" + version)
    release_names = [f"SkyInsight-{version}-Setup.exe", f"SkyInsight-{version}.zip", f"SkyInsight-{version}-SHA256.txt"]
    expected_release = {}
    for line in (root / "dist" / release_names[2]).read_text(encoding="utf-8-sig").splitlines():
        expected, name = line.split("  ", 1)
        if name not in release_names[:2]:
            raise ValueError("Unexpected release hash entry")
        assert digest_file(root / "dist" / name) == expected.upper(), name
        expected_release[name] = expected.upper()
    assert len(expected_release) == 2, "Missing release checksum"
    web_sources = [(root / "design/modern/pinterest.html", "index.html")]
    for folder in ("assets", "fonts"):
        web_sources.extend((p, folder + "/" + p.name) for p in (root / "design/modern" / folder).iterdir() if p.is_file())
    for source, relative in web_sources:
        assert digest_file(source) == digest_file(published / "Web" / relative), "Published Web differs: " + relative
    with ZipFile(root / "dist" / release_names[1]) as portable:
        assert digest_stream(portable.open("SkyInsight.exe")) == digest_file(published / "SkyInsight.exe")
        assert not any(Path(n).suffix.lower() in {".db", ".dat", ".pdb"} for n in portable.namelist())

    files = {}

    def add(path, relative):
        assert path.is_file() and not path.is_symlink(), str(path)
        relative = str(relative).replace("\\", "/")
        assert not relative.startswith("/") and ".." not in Path(relative).parts
        assert relative not in files, relative
        if path.suffix.lower() in {".db", ".db-wal", ".db-shm", ".dat", ".pfx", ".p12", ".pem", ".key"} or path.name.startswith(".env"):
            raise ValueError("Unexpected user/secret data candidate: " + relative)
        files[relative] = path

    for name in ("src", "design", "docs", "tests", "scripts", "installer", ".impeccable", "tools/InnoSetup"):
        for path in (root / name).rglob("*"):
            if path.is_file() and not set(path.relative_to(root / name).parts).intersection({"bin", "obj", "__pycache__"}):
                add(path, path.relative_to(root))
    for name in (".gitignore", "tech.txt", "design.md", "HANDOFF.md", "handoff/VERIFICATION.md"):
        add(root / name, name)
    for name in release_names:
        add(root / "dist" / name, "release/" + name)
    for name in ("qa-check-review.png", "qa-structured-analysis.png", "qa-connection-editor.png"):
        add(root / "dist" / name, "evidence/" + name)

    runtime_manifest = json.loads((root / "installer/prerequisites/manifest.json").read_text(encoding="utf-8"))["webView2"]
    runtime_file = root / "installer/prerequisites" / runtime_manifest["file"]
    assert digest_file(runtime_file) == runtime_manifest["sha256"].upper(), "WebView2 hash"
    assert "tools/InnoSetup/license.txt" in files
    assert "tools/InnoSetup/ISCC.exe" in files

    output_dir = root / "handoff"
    output_dir.mkdir(exist_ok=True)
    records = [{"path": name, "bytes": path.stat().st_size, "sha256": digest_file(path)} for name, path in sorted(files.items())]
    contents = {
        "applicationVersion": version, "handoffDate": args.date,
        "sourceSnapshot": "Working directory; original Git repository has no commits",
        "developmentGoal": "paused",
        "releaseSha256": expected_release,
        "excluded": ["historical releases", "test installers/install locations/logs/PIDs", ".git", "bin/obj", "SDK and NuGet caches", "Windows user data and credentials"],
        "files": records,
        "manifestNote": "This index lists payload files. FILES.sha256 also hashes this index; it excludes itself to avoid self-reference."
    }
    index = output_dir / "CONTENTS.json"
    index.write_text(json.dumps(contents, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    add(index, "handoff/CONTENTS.json")
    expected_hashes = {entry["path"]: entry["sha256"] for entry in records}
    expected_hashes["handoff/CONTENTS.json"] = digest_file(index)
    manifest = output_dir / "FILES.sha256"
    manifest.write_text("".join(expected_hashes[name] + "  " + name + "\n" for name in sorted(expected_hashes)), encoding="utf-8")
    add(manifest, "handoff/FILES.sha256")
    size = sum(path.stat().st_size for path in files.values())
    if shutil.disk_usage(output_dir).free < size + 128 * 1024 * 1024:
        raise OSError("Insufficient free space for handoff archive")
    output = output_dir / f"SkyInsight-{version}-development-handoff-{args.date}.zip"
    temporary = output.with_suffix(".zip.tmp")
    prefix = f"SkyInsight-{version}-Handoff/"
    try:
        with ZipFile(temporary, "w", allowZip64=True) as archive:
            for name, path in sorted(files.items()):
                compression = ZIP_STORED if path.suffix.lower() in {".exe", ".zip", ".woff2", ".png", ".7z"} else ZIP_DEFLATED
                archive.write(path, prefix + name, compress_type=compression, compresslevel=6)
        with ZipFile(temporary) as archive:
            assert archive.testzip() is None, "ZIP CRC failed"
            assert set(archive.namelist()) == {prefix + name for name in files}, "ZIP file list differs"
            for name, expected in expected_hashes.items():
                with archive.open(prefix + name) as stream:
                    assert digest_stream(stream) == expected, "ZIP SHA-256 failed: " + name
        temporary.replace(output)
    finally:
        if temporary.exists():
            temporary.unlink()
    checksum = output.with_suffix(".zip.sha256")
    checksum.write_text(digest_file(output) + "  " + output.name + "\n", encoding="utf-8")
    print(json.dumps({"archive": str(output), "bytes": output.stat().st_size, "files": len(files), "crcAndSha256": "verified", "checksum": str(checksum)}, ensure_ascii=False))


if __name__ == "__main__":
    main()
