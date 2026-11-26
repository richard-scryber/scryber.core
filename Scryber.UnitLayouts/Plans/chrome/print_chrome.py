#!/usr/bin/env python3
"""
Prints every case in Content/HTML/TableSplit/manifest.json that has "chrome": true with headless
Chrome, and writes the position of every line of text to Content/HTML/TableSplit/Chrome/<name>.json:
    [{"page": 1, "height": 841.9, "lines": [{"t": "Intro 1", "x": 20.0, "y": 21.4, "h": 13.9}, ...]}, ...]
y is from the top of the page, in points. The unit tests compare Scryber's layout with these.

Needs: Google Chrome in /Applications, and swiftc (Xcode command line tools) to build pdflines.
Usage: python3 print_chrome.py [name-filter] [--keep-pdf <folder>]
"""
import json, os, re, subprocess, sys, shutil, tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", "Content", "HTML", "TableSplit"))
OUT = os.path.join(ROOT, "Chrome")
CHROME = "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
DEFAULTS = open(os.path.join(HERE, "chrome-defaults.css")).read()


def pdflines_tool():
    exe = os.path.join(tempfile.gettempdir(), "scryber-pdflines")
    src = os.path.join(HERE, "pdflines.swift")
    if not os.path.exists(exe) or os.path.getmtime(exe) < os.path.getmtime(src):
        subprocess.run(["swiftc", "-O", src, "-o", exe], check=True)
    return exe


def lookup(path, ctx, model):
    obj = ctx if path.startswith("this.") else model
    for part in path.split(".")[1:]:
        obj = obj[part]
    return str(obj)


def expand(text, model, ctx=None):
    """Expands the simple handlebars used by the bound cases: {{#each model.x}}..{{/each}},
    {{this.p}} and {{model.p}}. Enough for these cases, not a general implementation."""
    out = []
    pos = 0
    for m in re.finditer(r"\{\{#each (model(?:\.\w+)+)\}\}(.*?)\{\{/each\}\}", text, re.S):
        out.append(text[pos:m.start()])
        items = model
        for part in m.group(1).split(".")[1:]:
            items = items[part]
        for item in items:
            out.append(re.sub(r"\{\{(this(?:\.\w+)+)\}\}", lambda v: lookup(v.group(1), item, model), m.group(2)))
        pos = m.end()
    out.append(text[pos:])
    text = "".join(out)
    return re.sub(r"\{\{(model(?:\.\w+)+)\}\}", lambda v: lookup(v.group(1), None, model), text)


def main():
    args = sys.argv[1:]
    keep = None
    if "--keep-pdf" in args:
        i = args.index("--keep-pdf")
        keep = args[i + 1]
        del args[i:i + 2]
    filt = args[0] if args else ""
    tool = pdflines_tool()
    os.makedirs(OUT, exist_ok=True)
    profile = tempfile.mkdtemp(prefix="scryber-chrome-")
    manifest = json.load(open(os.path.join(ROOT, "manifest.json")))
    done = 0
    for case in manifest:
        if not case["chrome"] or filt not in case["name"]:
            continue
        folder = os.path.join(ROOT, case["group"])
        src = open(os.path.join(folder, case["name"] + ".html")).read()
        if case["bound"]:
            src = expand(src, json.load(open(os.path.join(folder, case["name"] + ".json"))))
        src = src.replace("<style>", "<style>\n" + DEFAULTS + "\n</style>\n<style>", 1)
        tmp_html = os.path.join(folder, "_chrome_" + case["name"] + ".html")
        tmp_pdf = os.path.join(profile, case["name"] + ".pdf")
        open(tmp_html, "w").write(src)
        try:
            subprocess.run([CHROME, "--headless=new", "--disable-gpu", "--no-pdf-header-footer",
                            "--allow-file-access-from-files", f"--user-data-dir={profile}",
                            f"--print-to-pdf={tmp_pdf}", "file://" + tmp_html],
                           stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=True, timeout=120)
        finally:
            os.remove(tmp_html)
        lines = subprocess.run([tool, tmp_pdf], capture_output=True, text=True, check=True).stdout
        pages = json.loads(lines)
        with open(os.path.join(OUT, case["name"] + ".json"), "w") as f:
            json.dump(pages, f, indent=0)
        if keep:
            os.makedirs(keep, exist_ok=True)
            shutil.copy(tmp_pdf, keep)
        done += 1
        print(f"{case['name']}: {len(pages)} page(s)")
    shutil.rmtree(profile, ignore_errors=True)
    print(f"{done} Chrome reference(s) written to {OUT}")


if __name__ == "__main__":
    main()
