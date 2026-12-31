#!/usr/bin/env python3
"""Fetch Kiki The Rabbit (Plumberry Plains Vol. 2 free pack) into Assets/Models/Kiki/.

Why this is a build-time script instead of committed files:
  The Plumberry Plains Vol. 2 license allows embedding the assets in compiled
  projects (APKs, games) and modifying them, but does NOT allow redistributing
  the raw asset files. This repository is public, so the raw FBX files are not
  committed — they are downloaded from the official itch.io free download in
  CI (or locally by running this script) and only embedded in the built APK.

Usage:
  python3 Tools/fetch_kiki.py [target_dir] [--zip path/to/plumberry-plains-vol-2.zip]
"""

import http.cookiejar
import json
import os
import re
import sys
import urllib.parse
import urllib.request
import zipfile

GAME_SLUG = "plumberry-plains-vol-2-even-more-free-animal-friends-for-your-village"
GAME_PAGE = "https://chibipup.itch.io/" + GAME_SLUG
UA = "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36"

KIKI_FILES = [
    "exports/kiki-the-rabbit/kiki-the-rabbit.fbx",
    "exports/kiki-the-rabbit/kiki-the-rabbit@run.fbx",
    "exports/kiki-the-rabbit/kiki-the-rabbit@idle.fbx",
    "exports/kiki-the-rabbit/kiki-the-rabbit@pain.fbx",
]


def make_opener():
    jar = http.cookiejar.CookieJar()
    opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(jar))
    opener.addheaders = [("User-Agent", UA)]
    return opener


def read_text(opener, url):
    with opener.open(url, timeout=60) as resp:
        return resp.read().decode("utf-8", "replace")


def post_form(opener, url, data, referer=None):
    body = urllib.parse.urlencode(data).encode("utf-8")
    headers = {
        "Content-Type": "application/x-www-form-urlencoded",
        "X-Requested-With": "XMLHttpRequest",
    }
    if referer:
        headers["Referer"] = referer
    req = urllib.request.Request(url, data=body, headers=headers, method="POST")
    with opener.open(req, timeout=60) as resp:
        return resp.read().decode("utf-8", "replace")


def extract_csrf(html):
    m = re.search(r'csrf_token"\s+value="([^"]+)"', html)
    if not m:
        m = re.search(r'name="csrf_token"\s+value="([^"]+)"', html)
    if not m:
        raise RuntimeError("csrf_token not found on itch.io page")
    return m.group(1)


def download_pack(opener, dest):
    print("[fetch_kiki] opening itch.io page ...")
    page = read_text(opener, GAME_PAGE)
    csrf = extract_csrf(page)

    download_page_url = post_form(opener, GAME_PAGE + "/download_url", {"csrf_token": csrf}, GAME_PAGE)
    # The endpoint returns JSON {"url": "..."} (may be HTML-escaped).
    url = json.loads(download_page_url)["url"].replace("\\/", "/")
    dl_page = read_text(opener, url)
    csrf2 = extract_csrf(dl_page)

    m = re.search(r'data-upload_id="(\d+)"', dl_page)
    if not m:
        raise RuntimeError("upload id not found on itch.io download page")
    upload_id = m.group(1)

    file_url = GAME_PAGE + "/file/" + upload_id + "?source=game_download"
    resp = post_form(opener, file_url, {"csrf_token": csrf2}, url)
    payload = json.loads(resp)
    signed_url = payload.get("url")
    if not signed_url:
        raise RuntimeError("itch.io did not return a file url: " + resp[:300])

    print("[fetch_kiki] downloading pack zip ...")
    req = urllib.request.Request(signed_url, headers={"User-Agent": UA})
    with urllib.request.urlopen(req, timeout=300) as resp, open(dest, "wb") as out:
        while True:
            chunk = resp.read(1024 * 256)
            if not chunk:
                break
            out.write(chunk)
    print("[fetch_kiki] downloaded %d bytes -> %s" % (os.path.getsize(dest), dest))


def main():
    args = sys.argv[1:]
    zip_path = None
    target = "Assets/Models/Kiki"
    i = 0
    while i < len(args):
        if args[i] == "--zip":
            zip_path = args[i + 1]
            i += 2
        else:
            target = args[i]
            i += 1

    os.makedirs(target, exist_ok=True)

    if zip_path is None:
        cache_dir = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), ".cache")
        os.makedirs(cache_dir, exist_ok=True)
        zip_path = os.path.join(cache_dir, "plumberry-plains-vol-2.zip")
        if not os.path.exists(zip_path) or os.path.getsize(zip_path) < 100_000_000:
            opener = make_opener()
            download_pack(opener, zip_path)

    with zipfile.ZipFile(zip_path) as z:
        names = set(z.namelist())
        missing = [n for n in KIKI_FILES if n not in names]
        if missing:
            raise RuntimeError("Kiki files missing in pack: %s" % missing)
        for src in KIKI_FILES:
            dst = os.path.join(target, os.path.basename(src))
            with z.open(src) as fsrc, open(dst, "wb") as fdst:
                fdst.write(fsrc.read())
            print("[fetch_kiki] extracted %s (%d bytes)" % (dst, os.path.getsize(dst)))

    with open(os.path.join(target, "SOURCE.txt"), "w", encoding="utf-8") as f:
        f.write("Kiki The Rabbit — Plumberry Plains Vol. 2 by ChibiPup\n")
        f.write(GAME_PAGE + "\n")
        f.write("License: https://chibipup.itch.io/plumberry-plains-vol-2-even-more-free-animal-friends-for-your-village\n")
        f.write("Downloaded at build time by Tools/fetch_kiki.py (raw assets are not committed to this public repo).\n")
    print("[fetch_kiki] done")


if __name__ == "__main__":
    main()
