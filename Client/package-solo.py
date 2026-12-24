"""Package the StandaloneSolo publish output for a static host.

Serve the output at the site root, or pass --base-path for the sub-path it is served from.
"""
from pathlib import Path
import argparse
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
]:
    if old not in html:
        parser.error(f"index.html no longer contains: {old}")
    html = html.replace(old, new)
index.write_text(html)
# Static hosts answer unknown paths with 404.html; serving the app there lets Blazor route a reloaded deep link.
(args.output / "404.html").write_text(html)
