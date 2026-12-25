"""Package the StandaloneSolo publish output for a static host.

Serve the output at the site root, or pass --base-path for the sub-path it is served from.
"""
from pathlib import Path
from urllib.parse import quote
import argparse
import base64
import hashlib
import json
import re
import shutil

parser = argparse.ArgumentParser()
parser.add_argument("wwwroot", type=Path)
parser.add_argument("output", type=Path)
parser.add_argument("--base-path", default="/", help="URL path the site is served from, e.g. /treachery.online/")
args = parser.parse_args()
if not any((args.wwwroot / "_framework").glob("Treachery.Bots.*.wasm")):
    parser.error("Pass wwwroot from a published standalone client.")
if args.output.exists() and any(args.output.iterdir()):
    parser.error("Choose an empty output directory.")
base = "/" + args.base_path.strip("/") + "/" if args.base_path.strip("/") else "/"

shutil.copytree(args.wwwroot, args.output, dirs_exist_ok=True,
                ignore=shutil.ignore_patterns("*.br", "*.gz", "*.map", "*_DOS_*.mp3"))
index = args.output / "index.html"
html = index.read_text()
for old, new in [
    # The map has its own zoom. Without this, iOS zooms in on a field it finds too small and leaves the page like that.
    ('content="width=device-width, initial-scale=1.0"', 'content="width=device-width, initial-scale=1.0, maximum-scale=1.0"'),
    ("Online multiplayer game inspired by the Dune board game",
     "Single player Treachery with local saves and computer opponents"),
    ('<base href="/" />', f'<base href="{base}" />'),
    # Links are relative to the base above, so the Home Screen icon and app manifest work under any sub-path.
    ("<title>treachery.online</title>", """<title>Treachery Solo</title>
    <meta name="theme-color" content="#111920" />
    <meta name="apple-mobile-web-app-capable" content="yes" />
    <meta name="apple-mobile-web-app-title" content="Treachery" />
    <meta name="mobile-web-app-capable" content="yes" />
    <link rel="apple-touch-icon" sizes="180x180" href="solo-180.png" />
    <link rel="manifest" href="solo.webmanifest" />"""),
    ('<script src="js/solo-store.js"></script>',
     '<script src="js/solo-offline.js"></script>\n    <script src="js/solo-store.js"></script>'),
]:
    if old not in html:
        parser.error(f"index.html no longer contains: {old}")
    html = html.replace(old, new)
# Shown as an image, so that it is part of the offline copy, the map cannot load its font from another file.
board = args.output / "art" / "map.svg"
svg = board.read_text(encoding="utf-8")
font = "url('../OrthodoxHerbertarian.ttf')"
if font not in svg:
    parser.error(f"art/map.svg no longer contains: {font}")
encoded = base64.b64encode((args.output / "OrthodoxHerbertarian.ttf").read_bytes()).decode()
board.write_text(svg.replace(font, f"url('data:font/ttf;base64,{encoded}')"), encoding="utf-8")
# The offline copy (solo-sw.js) keeps everything but the rulebook PDFs, which are only kept once opened online.
# Its version follows the content, so a rebuilt site replaces the copy on the next visit with the server running.
skip = {"404.html", "solo-sw.js"}
files = sorted(p for p in args.output.rglob("*")
               if p.is_file() and p.name not in skip and p.suffix.lower() != ".pdf")


def digest():
    result = hashlib.sha256(Path(__file__).read_bytes())
    for path in files:
        result.update(path.relative_to(args.output).as_posix().encode())
        result.update(hashlib.sha256(path.read_bytes()).digest())
    return result.hexdigest()


# A short version for the lobby, so that a player can tell which build is running.
index.write_text(html)
label = digest()[:4].upper()
html = html.replace("</title>", f"""</title>
    <style>:root {{ --solo-version: "{label}"; }}</style>""", 1)
# Browsers may reuse a file with the same address from memory, without asking the offline copy: after an update the new page then ran
# the old game. So the addresses carry the version too. (Other files under _framework have a fingerprint in their name; dotnet.js lists them.)
html, stamped = re.subn(r'(<(?:script|link)\b[^>]*?(?:src|href)="(?!https?:)[^"?]+\.(?:js|css))(?:\?[^"]*)?"', rf'\1?v={label}"', html)
if stamped != html.count("<script src=") + html.count('rel="stylesheet"'):
    parser.error("Not every script and stylesheet in index.html got a version.")
blazor = args.output / "_framework" / "blazor.webassembly.js"
loader = blazor.read_text(encoding="utf-8")
if loader.count('import("./dotnet.js")') != 1:
    parser.error("_framework/blazor.webassembly.js no longer loads ./dotnet.js once.")
blazor.write_text(loader.replace('import("./dotnet.js")', f'import("./dotnet.js?v={label}")'), encoding="utf-8")
index.write_text(html)
# Static hosts answer unknown paths with 404.html; serving the app there lets Blazor route a reloaded deep link.
(args.output / "404.html").write_text(html)

assets = {"version": digest()[:16],
          "files": [quote(p.relative_to(args.output).as_posix()) for p in files]}
# Written into the worker itself: browsers look for a new version by comparing the worker script.
worker = args.output / "solo-sw.js"
placeholder = "self.soloAssets = { version: 'dev', files: [] };"
script = worker.read_text()
if placeholder not in script:
    raise SystemExit(f"{worker} no longer contains: {placeholder}")
worker.write_text(script.replace(placeholder, f"self.soloAssets = {json.dumps(assets)};"))
print(f"Version {label}")
