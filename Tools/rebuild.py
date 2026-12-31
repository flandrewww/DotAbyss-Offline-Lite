"""Verify the published source tree, or reproduce the Windows beta offline.

This script never searches a game installation, reads a save, or downloads files.
Run with --help for the optional local inputs.
"""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / "Source"
REL = SRC / "Release"
PROFILES = ROOT / "Profiles"
CSC_SHA = "c9b43db498213e8e8ca5d7e03a25defdda2031d5e025553b8eb9773f79ebd226"
EXPECTED, SETUP = (ROOT / "SHA256SUMS.txt").read_text(encoding="utf8").split()


def check(ok, reason):
    if not ok:
        raise ValueError(reason)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def load(path):
    return json.loads(path.read_bytes())


def encode(data):
    return json.dumps(data, ensure_ascii=False, separators=(",", ":")).encode()


def modules(orders):
    patches = load(SRC / "Patches/Story.json") | load(SRC / "Patches/Battle.json")
    table = {}
    for plugins in orders.values():
        for files in plugins.values():
            for name in files:
                if name in table:
                    continue
                path = SRC / name
                check(name.endswith(".cs") and path.resolve() == path
                      and path.is_relative_to(SRC), name)
                if name in patches:
                    row = patches.pop(name)
                    original = "dotabyss-20261012/tools/client-mod/" + name.split("/", 1)[1]
                    changes = [[a, b, "".join(lines)] for a, b, lines in row["changes"]]
                    digest = row["sha"]
                else:
                    text = path.read_text(encoding="utf-8-sig")
                    original, changes, digest = "", [[0, 0, text]], sha(text.encode())
                table[name] = dict(original=original, sha=digest, changes=changes)
    check(not patches and len(table) == 127, "Unexpected plugin source list")
    return table


def verify_upstream(path, pin, table):
    check(sha(path.read_bytes()) == pin["archives"]["source.zip"][1], "Wrong source.zip")
    with zipfile.ZipFile(path) as archive:
        for reader in pin["readers"].values():
            archive.getinfo(reader)
        for name, row in table.items():
            before = archive.read(row["original"]) if row["original"] else b""
            lines = before.decode("utf-8-sig").replace("\r\n", "\n").splitlines(True)
            for start, stop, replacement in reversed(row["changes"]):
                check(0 <= start <= stop <= len(lines), name)
                lines[start:stop] = [replacement]
            check(sha("".join(lines).encode()) == row["sha"], name)
    print(f"PASS upstream archive and {len(table)} plugin sources")


def payload(upstream):
    # Order is significant for the build ID stored in existing installations.
    profile = load(PROFILES / "1.21.0.json")
    pins = load(PROFILES / "build.json")
    body = load(PROFILES / "runtime-1.21.0.json")["body"]
    check(len(body) == 46 and profile["body"].items() <= body.items(), "Body manifest")
    pin = dict(archives=pins.pop("archives"), body=body)
    expected = pins.pop("build")
    pin.update(pins)
    orders = load(PROFILES / "orders.json")
    check({k.lower(): list(v) for k, v in orders.items()} ==
          {k: list(v["plugins"]) for k, v in profile["modes"].items()}, "Mode mismatch")
    table = modules(orders)
    if upstream:
        verify_upstream(upstream, pin, table)
    schema = {name: {"columns": [{"property_hint": c} for c in columns]}
              for name, columns in load(PROFILES / "columns.json").items()}
    files = {
        "orders.json": encode(orders),
        "modules.json": encode(table),
        "profile.json": encode(profile),
        "Research/MasterData/master-schema.json": encode(schema),
        "defaults.ini": (REL / "defaults.ini").read_bytes(),
        "main.py": (REL / "main.py").read_bytes(),
        "prepare.py": (REL / "prepare.py").read_bytes(),
        "FirstBuild.cs": (REL / "FirstBuild.cs").read_bytes(),
        "resources.py": (SRC / "App/resources.py").read_bytes(),
        "generate_video_pools.py": (SRC / "GachaPlugin/generate_video_pools.py").read_bytes(),
        "battle_catalog.py": (SRC / "Battle/BattlePractice/catalog.py").read_bytes(),
        "build_probe_data.py": (SRC / "Research/build_probe_data.py").read_bytes(),
    }
    for name, data in files.items():
        if name.endswith(".py"):
            compile(data, name, "exec")
    pin["build"] = sha(encode(pin) + encode({k: sha(v) for k, v in files.items()}))
    check(pin["build"] == expected, "Source or profile mismatch: " + pin["build"])
    files["inputs.json"] = encode(pin)
    print("PASS application build", pin["build"])
    return files, pin


def compile_exe(work, csc, setup=False):
    output = work / (SETUP if setup else "DotAbyssLite.exe")
    args = [csc, "/nologo", "/optimize+", "/deterministic+", "/target:winexe",
            "/codepage:65001", "/r:System.Drawing.dll", "/r:System.Windows.Forms.dll",
            "/r:System.IO.Compression.dll", f"/pathmap:{work}=temp",
            f"/win32icon:{SRC / 'Manager/Lite.ico'}", f"/out:{output}"]
    if setup:
        args.append("/define:SETUP")
        args.extend(f"/resource:{work / name},{name}" for name in ("payload", "terms", "body"))
    subprocess.run([*args, REL / "Launcher.cs", REL / "Skyline.cs"], check=True, cwd=work)
    subprocess.run([output, "--self-test"], check=True, cwd=work, timeout=60)
    return output


def package(work, runtime, csc, files, pin):
    check(sha(csc.read_bytes()) == CSC_SHA, "Use the .NET Framework Roslyn 4.8.0 compiler")
    runtime = runtime.resolve()
    locked = load(REL / "runtime.lock.json")

    def read_runtime(name):
        path = runtime / name
        check(path.is_relative_to(runtime) and path.resolve() == path, name)
        data = path.read_bytes()
        check(sha(data) == locked[name], "Runtime mismatch: " + name)
        return data

    terms = ("DotAbyss Lite 2.0 Beta 1.2\r\n仅用于已自行安装游戏的本机测试。请遵守游戏和各组件的使用条款。"
             "游戏文件、图像、音视频、主表、存档和账户信息均不随包提供。\r\n\r\n"
             "安装时获取以下依赖，支持同名文件放在安装器旁。均按 SHA-256 核验。\r\n")
    terms += "\r\n".join(n + "   " + url + "\r\n" + h for n, (url, h) in pin["archives"].items())
    for prefix, name in (("\r\n\r\n", "NOTICE.txt"), ("\r\n", "LICENSE.txt")):
        terms += prefix + read_runtime(name).decode("utf-8-sig").replace("\r\n", "\n")
    # The two .NET resources were written in Windows text mode. The notice
    # inside the ZIP was written as raw UTF-8, without newline translation.
    (work / "terms").write_text(terms, encoding="utf8", newline="\r\n")
    body = "".join(h + " " + n + "\n" for n, h in pin["body"].items())
    (work / "body").write_text(body, encoding="utf8", newline="\r\n")
    launcher = compile_exe(work, csc)
    with zipfile.ZipFile(work / "payload", "w") as archive:
        def add(name, data):
            entry = zipfile.ZipInfo(name, (2026, 12, 30, 0, 0, 0))
            archive.writestr(entry, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=6)

        for name in sorted(locked):
            add("Program/Runtime/" + name, read_runtime(name))
        for name in sorted(files):
            add("Program/App/" + name, files[name])
        add(launcher.name, launcher.read_bytes())
        add("使用说明.txt", b"\xef\xbb\xbf" + (REL / "使用说明.txt").read_bytes())
        add("Program/NOTICE.txt", terms.encode())
    installer = compile_exe(work, csc, setup=True)
    result = installer.read_bytes()
    check(sha(result) == EXPECTED, "Setup SHA-256 differs: " + sha(result))
    print("PASS both WinForms self-tests and installer SHA-256", EXPECTED)
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--upstream", type=Path, help="Also check sources against the pinned source.zip")
    parser.add_argument("--runtime", type=Path, help="Matching Program/Runtime directory")
    parser.add_argument("--csc", type=Path, help="Matching Library/Compiler/csc.exe")
    parser.add_argument("--output", type=Path, help="Keep the verified installer at a new file path")
    args = parser.parse_args()
    if bool(args.runtime) != bool(args.csc) or (args.output and not args.csc):
        parser.error("Provide --runtime and --csc together for a full rebuild")
    files, pin = payload(args.upstream)
    if args.csc:
        with tempfile.TemporaryDirectory() as tmp:
            result = package(Path(tmp).resolve(), args.runtime, args.csc.resolve(), files, pin)
        if args.output:
            with args.output.open("xb") as f:
                f.write(result)


if __name__ == "__main__":
    main()
