"""Turn the output of package-solo.py into one HTML file that a PC opens with a double click.

A page opened from disk may not load other files the way the game does, so this file holds all of them.
"""
from pathlib import Path
import argparse
import base64
import gzip
import mimetypes
import re

parser = argparse.ArgumentParser()
parser.add_argument("site", type=Path, help="output folder of package-solo.py")
parser.add_argument("output", type=Path, help="the HTML file to write")
args = parser.parse_args()

page = (args.site / "index.html").read_text(encoding="utf-8")
types = {".wasm": "application/wasm", ".js": "text/javascript", ".svg": "image/svg+xml", ".webp": "image/webp", ".mp3": "audio/mpeg"}
used = set()


def swap(pattern, replacement, expected=None):
    global page
    page, count = re.subn(pattern, replacement, page)
    if count == 0 or expected not in (None, count):
        parser.error(f"index.html has {count} of: {pattern}")


def read(path):
    used.add(path)
    return (args.site / path).read_text(encoding="utf-8")


def inline_style(match):
    path = match[1].split("?")[0]

    def font(url):
        file = (Path(path).parent / url[1]).as_posix().replace("css/../", "")
        used.add(file)
        return f"url(data:font/ttf;base64,{base64.b64encode((args.site / file).read_bytes()).decode()})"
    css = re.sub(r"""url\(["']?((?!data:|#)[^"')]+)["']?\)""", font, read(path))
    return f"<style>{css}</style>"


def inline_script(match):
    path = match[1].split("?")[0]
    script = read(path)
    if path == "js/solo-offline.js":
        return ""  # There is nothing to keep for later: this file is the offline copy.
    if "</script" in script.lower() or "<!--" in script:
        parser.error(f"{path} cannot be put inside a page.")
    if path.endswith("blazor.webassembly.js"):
        return f'<script autostart="false">{script}</script>'
    return f"<script>{script}</script>"


swap(r'\s*<link rel="(?:apple-touch-icon|manifest)"[^>]*>', "", 2)
swap(r'<link rel="stylesheet" href="([^"]+)"\s*/?>', inline_style)
swap(r'<script src="([^"]+)"></script>', inline_script)
icon = base64.b64encode((args.site / "favicon.ico").read_bytes()).decode()
loader = (Path(__file__).parent / "solo-single-file.js").read_text(encoding="utf-8")
swap(r'<base href="[^"]*" />', lambda _: f'<link rel="icon" href="data:image/x-icon;base64,{icon}">\n    <script>{loader}</script>', 1)

used |= {"index.html", "404.html", "favicon.ico", "solo-sw.js", "solo.webmanifest", "solo-180.png", "solo-192.png", "solo-512.png"}
files = []
for file in sorted(args.site.rglob("*")):
    path = file.relative_to(args.site).as_posix()
    if file.is_dir() or path in used:
        continue
    data = file.read_bytes()
    if path.startswith("_framework/") and file.suffix == ".js":
        # These look for the other files next to themselves, which does not work from an address in memory.
        data = data.replace(b"import.meta.url", f'new URL("{path}",document.baseURI).href'.encode())
    kind = types.get(file.suffix) or mimetypes.guess_type(file.name)[0]
    if not kind:
        parser.error(f"What kind of file is {path}?")
    packed = gzip.compress(data, 9, mtime=0)
    zipped = len(packed) < 0.95 * len(data)
    files.append(f'<script type="text/plain" data-file="{path}" data-kind="{kind}"{" data-zipped" if zipped else ""}>'
                 f'{base64.b64encode(packed if zipped else data).decode()}</script>')

swap(r"</body>", lambda _: "\n".join(files) + "\n<script>soloFiles.start();</script>\n</body>", 1)
args.output.write_text(page, encoding="utf-8")
print(f"{args.output.name}: {len(files)} files, {args.output.stat().st_size / 1e6:.0f} MB")
