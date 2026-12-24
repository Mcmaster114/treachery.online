"""Package the StandaloneSolo publish output for a root-mounted static host."""
from pathlib import Path
import argparse
import shutil

parser = argparse.ArgumentParser()
parser.add_argument("wwwroot", type=Path)
parser.add_argument("output", type=Path)
args = parser.parse_args()
if not any((args.wwwroot / "_framework").glob("Treachery.Bots.*.wasm")):
    parser.error("Pass wwwroot from a published standalone client.")
if args.output.exists() and any(args.output.iterdir()):
    parser.error("Choose an empty output directory.")
shutil.copytree(args.wwwroot, args.output, dirs_exist_ok=True,
                ignore=shutil.ignore_patterns("*.br", "*.gz", "*.map", "*_DOS_*.mp3"))
index = args.output / "index.html"
html = index.read_text().replace("Online multiplayer game inspired by the Dune board game",
                                 "Single player Treachery with local saves and computer opponents")
html = html.replace("<title>treachery.online</title>", """<title>Treachery Solo</title>
    <meta name="theme-color" content="#111920" />
    <meta name="apple-mobile-web-app-capable" content="yes" />
    <meta name="apple-mobile-web-app-title" content="Treachery" />
    <meta name="mobile-web-app-capable" content="yes" />
    <link rel="apple-touch-icon" sizes="180x180" href="/solo-180.png" />
    <link rel="manifest" href="/solo.webmanifest" />""")
index.write_text(html)
