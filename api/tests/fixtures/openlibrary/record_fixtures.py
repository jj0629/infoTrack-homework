"""Records real Open Library responses used as test fixtures.

Run from this folder:  python3 record_fixtures.py            (records only fixtures that don't exist yet)
                       python3 record_fixtures.py --force    (re-records everything; may change golden test results)
Each request below is one the search pipeline makes for a golden test query
(the brief's examples plus two edge cases). Responses are saved verbatim as
<name>.json, and manifest.json records the URL and date of each.
Requests are spaced 1.2 s apart to stay well under Open Library's 3 req/s limit.
"""
import datetime
import json
import os
import sys
import time
import urllib.parse
import urllib.request

BASE = "https://openlibrary.org"
USER_AGENT = "FindThatBook/0.1 (+https://github.com/jj0629/infoTrack-homework)"
FIELDS = "key,title,subtitle,author_key,author_name,first_publish_year,cover_i,edition_count"


def search(**params):
    params = {**params, "fields": FIELDS, "limit": "20"}
    return "/search.json?" + urllib.parse.urlencode(params)


REQUESTS = {
    # tolkien hobbit illustrated deluxe 1937
    "search_title-hobbit_author-tolkien": search(title="hobbit", author="tolkien"),
    "search_q-tolkien-hobbit-illustrated-deluxe-1937": search(q="tolkien hobbit illustrated deluxe 1937"),
    "editions_OL219602W": "/works/OL219602W/editions.json?limit=5",
    # hobbit dixon (exact title, contributor-only author)
    "search_title-hobbit_author-dixon": search(title="hobbit", author="dixon"),
    "search_q-hobbit-dixon": search(q="hobbit dixon"),
    # hobbit dickens (title matches, author conflicts)
    "search_title-hobbit_author-dickens": search(title="hobbit", author="dickens"),
    "search_q-hobbit-dickens": search(q="hobbit dickens"),
    "search_title-hobbit": search(title="hobbit"),
    # dickens (author only)
    "search_author-dickens_sort-editions": search(author="dickens", sort="editions"),
    "search_q-dickens": search(q="dickens"),
    # tale two cities (title only, missing words)
    "search_title-tale-two-cities": search(title="tale two cities"),
    "search_q-tale-two-cities": search(q="tale two cities"),
    # mark huckleberry (partial names)
    "search_title-huckleberry_author-mark": search(title="huckleberry", author="mark"),
    "search_q-mark-huckleberry": search(q="mark huckleberry"),
    "search_title-adventures-of-huckleberry-finn_author-mark-twain": search(title="adventures of huckleberry finn", author="mark twain"),
    # austen bennet (character hint)
    "search_author-austen_sort-editions": search(author="austen", sort="editions"),
    "search_q-austen-bennet": search(q="austen bennet"),
    "search_title-pride-and-prejudice_author-jane-austen": search(title="pride and prejudice", author="jane austen"),
    # work records, used to fill gaps (first year, covers, subtitle)
    "work_OL27482W": "/works/OL27482W.json",
    "work_OL219602W": "/works/OL219602W.json",
    # editions with only a free-text "by" statement (no structured roles)
    "editions_OL14926865W": "/works/OL14926865W/editions.json?limit=5",
    # twilight meyer
    "search_title-twilight_author-meyer": search(title="twilight", author="meyer"),
    "search_q-twilight-meyer": search(q="twilight meyer"),
}


def main():
    force = "--force" in sys.argv
    manifest = {}
    if os.path.exists("manifest.json"):
        with open("manifest.json", encoding="utf-8") as f:
            manifest = json.load(f)
    for name, path in REQUESTS.items():
        if not force and os.path.exists(f"{name}.json"):
            continue
        url = BASE + path
        request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
        with urllib.request.urlopen(request, timeout=30) as response:
            data = json.load(response)
        with open(f"{name}.json", "w", encoding="utf-8") as f:
            json.dump(data, f, indent=2, ensure_ascii=False)
            f.write("\n")
        manifest[name] = {"url": url, "recorded_utc": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")}
        print(f"saved {name}.json")
        time.sleep(1.2)
    with open("manifest.json", "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2)
        f.write("\n")


if __name__ == "__main__":
    main()
