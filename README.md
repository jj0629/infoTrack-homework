# Find That Book

Type whatever you remember about a book (`tolkien hobbit illustrated deluxe 1937`, `mark huckleberry`, `austen bennet`) and get a short, ranked list of the books it most likely refers to, each with a one-sentence reason grounded in catalogue data.

Built for the InfoTrack *Find That Book* technical challenge: a **.NET 10** Web API, a **React + TypeScript** UI styled with **Glisse** (Liquid Glass components), **Gemini** for understanding queries and writing explanations, and **Open Library** for book data.

<p align="center">
  <img src="docs/images/search-light.webp" alt="Search results for 'hobbit dixon': the Hobbit graphic novel as best match (tier 2, exact title, Dixon credited as adaptor), followed by near-title matches" width="49%">
  <img src="docs/images/search-dark.webp" alt="The same search in dark mode" width="49%">
</p>

> Screenshots were taken from the running UI with recorded API responses (real Open Library data and covers).

## Contents

- [Quick start (Docker)](#quick-start-docker)
- [Getting a Gemini API key](#getting-a-gemini-api-key)
- [Running without Docker](#running-without-docker)
- [Configuration](#configuration)
- [Features](#features)
- [How it works](#how-it-works)
- [API](#api)
- [Design decisions and assumptions](#design-decisions-and-assumptions)
- [Testing strategy](#testing-strategy)
- [Security](#security)
- [Known limitations](#known-limitations)
- [Future improvements](#future-improvements)
- [How this was built (with AI)](#how-this-was-built-with-ai)
- [Project structure](#project-structure)

---

## Quick start (Docker)

You need [Docker](https://docs.docker.com/get-docker/) with Compose (Docker Desktop includes both).

```bash
git clone https://github.com/jj0629/infoTrack-homework.git
cd infoTrack-homework
cp .env.example .env        # then put your Gemini key after GEMINI_API_KEY= (see below)
docker compose up --build   # the first build takes a few minutes
```

Open **http://localhost:8080**. The status pills at the top show whether the API, Gemini and Open Library are reachable. Stop with `Ctrl+C` or `docker compose down`.

**No key?** The app still runs: it falls back to plain-code query parsing and template explanations, and says so with a banner (*"AI assistance isn't set up on this server"*). Results are still ranked by the same rules.

## Getting a Gemini API key

1. Go to [Google AI Studio](https://aistudio.google.com) and sign in with a Google account.
2. Choose **Get API key**, then **Create API key**. The free tier is enough for this app.
3. Put it in `.env` (for Docker) **or** in .NET user-secrets (for running the API directly):

   ```bash
   # Docker: edit .env
   GEMINI_API_KEY=your-key-here

   # Without Docker: stored in your user profile, outside the repository
   cd api
   dotnet user-secrets set "Gemini:ApiKey" "your-key-here" --project src/FindThatBook.Api
   ```

`.env` is gitignored, and the key is only ever sent to Google in a request header, never in a URL or a log. The default model is `gemini-3.5-flash-lite` (set `GEMINI_MODEL` to change it). Gemini's free-tier rate limits apply per Google Cloud project and are shown in AI Studio; when they're reached, searches fall back to non-AI matching rather than failing.

## Running without Docker

Prerequisites: **.NET 10 SDK** and **Node.js 22.12+**.

```bash
# Terminal 1: the API on http://localhost:5190 (opens interactive API docs at /scalar)
cd api
dotnet run --project src/FindThatBook.Api

# Terminal 2: the UI on http://localhost:5173 (proxies /api to the API, so no CORS setup)
cd web
npm install
npm run dev
```

## Configuration

Docker reads `.env`; the API also reads `appsettings.json`, environment variables (`Section__Key`) and, in Development, user-secrets.

| `.env` (Docker) | API setting | Default | What it does |
|---|---|---|---|
| `GEMINI_API_KEY` | `Gemini:ApiKey` | *(none)* | Enables AI. Without it, the non-AI fallbacks are used. |
| `GEMINI_MODEL` | `Gemini:Model` | `gemini-3.5-flash-lite` | Gemini model id. |
| `OPENLIBRARY_CONTACT_EMAIL` | `OpenLibrary:ContactEmail` | *(none)* | Sent in the User-Agent. Open Library allows identified clients 3 requests/s instead of 1. |
| `RATE_LIMIT_PERMIT_LIMIT` | `RateLimiting:PermitLimit` | `60` | Searches allowed per client per window. |
| `RATE_LIMIT_WINDOW_SECONDS` | `RateLimiting:WindowSeconds` | `60` | Rate-limit window. |
| `WEB_PORT` | | `8080` | Port the app is served on. |
| | `RateLimiting:Enabled` | `true` | Turns per-client rate limiting off. |
| | `Search:TotalBudget` | `00:00:10` | Time budget for one search. |
| | `Gemini:ThinkingLevel` | `MINIMAL` | Gemini 3 thinking level (empty = model default). |
| | `ReverseProxy:TrustForwardedHeaders` | `false` | Trust nginx's `X-Forwarded-For` (on in Docker, where the API is only reachable through nginx). |

## Features

**Search**
- Accepts sparse, dense/noisy and ambiguous queries: titles, authors, characters, years and edition words in any mix.
- Gemini reads the query into up to three hypotheses (title, author, year, edition words), including an **inferred** book from a character hint (`austen bennet` → *Pride and Prejudice*).
- A five-tier **matching hierarchy** with tie-breakers, **primary-author vs contributor** resolution (`hobbit dixon` → the graphic novel, *"Charles Dixon is listed as an adaptor, not the author; J.R.R. Tolkien is the primary author"*), duplicate-record merging and collection/adaptation/study-guide detection.
- Up to 5 results, each with a one-sentence explanation written from the facts the matcher found.
- Optional **AI re-rank** that can reorder books only *within* a tier.

**Resilience**
- Works without Gemini (no key, rate-limited, slow or failing): fallback parser + template explanations, clearly labelled.
- A 10-second search budget: slow optional steps are skipped rather than failing the search; only "no catalogue answer in time" is an error (504).

**Interface**
- Liquid Glass UI (Glisse) with light and dark mode, from 320 px phones to desktops.
- Search state in the URL: refresh, share and back/forward all work.
- Live **status pills** for the API, Gemini and Open Library.
- **How results are ranked**: an expandable ladder of the tiers, opening at the tier of the result you clicked, with clickable example searches.
- **Usage & limits** and **About** panels showing the server's real settings and the model in use.
- Every state handled: loading, empty with tips, errors with *Try again* and a reference id, rate-limit countdown, "AI unavailable" banner.

<p align="center">
  <img src="docs/images/ranking-rules.webp" alt="The 'How results are ranked' ladder opened at tier 2 (exact title + contributor), showing the rule, requirement pills and an example" width="46%">
  <img src="docs/images/mobile.webp" alt="The app on a phone-sized screen" width="23%">
</p>

## How it works

### Architecture

```mermaid
flowchart LR
    user([Browser]) -->|":8080"| nginx

    subgraph web["web container · nginx (non-root)"]
        nginx["nginx<br/>serves the React app<br/>proxies /api"]
    end

    subgraph apic["api container · ASP.NET Core (non-root, no published port)"]
        Api["Api<br/>endpoints · validation<br/>rate limit · ProblemDetails"]
        Core["Core<br/>search pipeline · matching<br/>fallbacks · no I/O"]
        Infra["Infrastructure<br/>Open Library + Gemini clients"]
        Api --> Core
        Api --> Infra
        Infra -->|implements ports| Core
    end

    nginx -->|/api| Api
    Infra -->|"search · works · editions<br/>3 req/s, cached"| OL[(Open Library)]
    Infra -->|"generateContent ≤ 2 per search<br/>models.get for status"| Gemini[(Gemini)]
```

- **Core** holds everything that decides *which book is the answer*: domain models, text normalization, matching, the search orchestrator and the non-AI fallbacks. It has no HTTP or I/O and references no other project (an architecture test enforces this). It defines **ports** (`IBookCatalog`, `IQueryExtractor`, `IExplanationWriter`, `IDependencyProbe`) that Infrastructure implements.
- **Infrastructure** talks to the outside world: typed `HttpClient`s with rate limiting, caching, timeouts, retry and a circuit breaker, plus Gemini prompts and response validation.
- **Api** is a thin minimal-API layer: validation, sanitizing, rate limiting, error responses and OpenAPI docs.
- In Docker, the browser only talks to nginx, so the UI and API share one origin and the API isn't exposed at all.

### One search, step by step

```mermaid
flowchart TD
    Q[/"Query"/] --> S["Sanitize and validate<br/>(400 if empty or over 200 characters)"]
    S --> U{"Gemini: extract hypotheses<br/>(max 2.5 s)"}
    U -- answered --> G["HypothesisGuard<br/>drops 'literal' guesses using words the user didn't type"]
    U -- "no key · 429 · timeout · bad answer" --> F["Fallback parser<br/>year + edition words + free terms"]
    G -- "nothing usable" --> F
    G --> R1
    F --> R1["Round 1, in parallel:<br/>structured search + raw keyword search"]
    R1 -- "Open Library down" --> E503["503"]
    R1 -- "over the 10 s budget" --> E504["504"]
    R1 --> K1["Rank"]
    K1 -- "nothing at tier 3 or better, and time left" --> R2["Round 2: other hypotheses,<br/>title only, the author's top works"]
    R2 --> K1
    K1 --> RF["Refine the top 5: contributor roles from editions,<br/>missing year/cover (skipped if short of time)"]
    RF --> K2["Rank again"]
    K2 --> X{"Gemini: explain the top 5<br/>+ optional re-rank (max 2.5 s)"}
    X -- answered --> V["Check every sentence;<br/>re-rank applied only within tiers"]
    X -- fails --> T["Template explanations"]
    V --> OUT[/"Results + ai_assisted"/]
    T --> OUT
```

```mermaid
sequenceDiagram
    participant B as Browser
    participant N as nginx
    participant A as API
    participant G as Gemini
    participant O as Open Library
    B->>N: GET /api/books/search?q=hobbit dixon
    N->>A: forwarded (X-Forwarded-For)
    A->>G: extract: the query, sent as JSON data
    G-->>A: { title: "hobbit", author: "dixon" }
    par in parallel
        A->>O: search.json?title=hobbit&author=dixon
        A->>O: search.json?q=hobbit dixon
    end
    A->>O: editions of multi-author works (roles)
    A->>G: explain: facts for the top 5, nothing else
    G-->>A: one sentence each
    A-->>B: 5 ranked results, ai_assisted: true
```

**Gemini's job is to understand the query and phrase the explanations; plain, tested code decides the answer.** That keeps ranking deterministic and explainable, makes it testable without a network, and means the app still works when Gemini doesn't.

### The matching hierarchy

Every candidate is compared with every hypothesis; it keeps its strongest classification.

```mermaid
flowchart TD
    T{"Title"} -->|exact| A1{"Author"}
    T -->|near| A2{"Author"}
    T -->|none given| A3{"Author"}
    T -->|"doesn't match"| A4{"Author credited?"}
    A1 -->|"primary, or none given"| T1["Tier 1 · Exact title + primary author"]
    A1 -->|"contributor only"| T2["Tier 2 · Exact title + contributor"]
    A1 -->|"someone else"| T5["Tier 5 · Weak"]
    A2 -->|"matches, or none given"| T3["Tier 3 · Near title + author"]
    A2 -->|"someone else"| T5
    A3 -->|primary| T4["Tier 4 · Author only (most-published works)"]
    A3 -->|contributor| T5
    A4 -->|yes| T5
    A4 -->|no| D["Dropped: unrelated keyword noise"]
```

| | Rule |
|---|---|
| **Exact title** | The same significant words in the same order, ignoring case, accents, punctuation, small words (*the, of, and…*), a leading article, bracketed notes like `[adaptation]` and subtitles. One-letter typos are allowed in words of 5+ letters. So `tale two cities` is an exact match for *A Tale of Two Cities*. |
| **Near title** | Every significant word of the query's title appears in the book's title. |
| **Author match** | Every word of the named author appears in a credited person's name (`tolkien` ↔ *J.R.R. Tolkien*; `J. R. R.` and `J.R.R.` normalize alike). |
| **Within a tier** | Literal before inferred hypotheses → a matching publication year → collections, adaptations and study guides last → most editions first. |
| **Unmatched words** | If the no-AI parser can't place some typed words in a book's title or authors, that book is at best Weak, and the explanation says which words didn't match. |

**Primary author vs contributor.** Open Library's work records list adaptors and illustrators as equal authors with no roles (the Hobbit graphic novel lists *Dixon, Deming, Tolkien*, Dixon first). So for each title, the work with the **most editions** is treated as canonical: authors also on it are **primary**, the rest are **contributors**, and their roles (*adaptor*, *illustrator*) come from edition records, which do have them. A book with the same title but no shared author (a different book) keeps its own authors as primary.

**Duplicate records** are merged: a work with the same title, fewer editions, and every author also on a bigger record (matched by key *or* name, since Open Library also has duplicate author records) is folded into it.

### Explanations

The matcher records **match facts** for each result (tier, title/author match, primary authors, contributors with roles, year, variant, unmatched words). Gemini receives *only those facts* and writes one plain sentence per book; each sentence is checked (one line, ≤ 40 words, no markdown or links, known id) and any that fail are replaced by a template built from the same facts, e.g. *"Exact title match; J.R.R. Tolkien is the primary author; Charles Dixon and Sean Deming listed as adaptors."*

### Frontend

```mermaid
flowchart LR
    URL[("URL ?q=&rerank=")] <--> useUrlState
    useUrlState --> App
    App --> useBookSearch & useServiceStatus & useAppInfo
    useBookSearch & useServiceStatus & useAppInfo --> Client["ApiClient (via React Context)<br/>snake_case → camelCase · errors → AppError"]
    Client --> API[("/api")]
    App --> UI["TopBar · SearchHero · ResultsSection · ResultCard<br/>RankingRulesModal · Usage · About"]
```

The search lives in the URL; `useBookSearch` cancels a stale request when a new one starts; every failure becomes one `AppError` with a user-ready message and the server's trace id. Only the mapper knows the API's spelling.

## API

Interactive docs (Scalar) run at `/scalar` in Development; the OpenAPI document is at `/openapi/v1.json`.

| Endpoint | Purpose |
|---|---|
| `GET /api/books/search?q=…&rerank=false` | Up to 5 ranked results. `400` invalid query · `429` rate limited · `503` Open Library down · `504` over the time budget. |
| `GET /api/ranking-rules` | The tiers and within-tier order, from Core (the UI's ladder renders these). |
| `GET /api/about` | Version, AI model and whether it's configured, and the limits in force. |
| `GET /api/status` | `live` / `no_connection` / `not_configured` for the API, Gemini and Open Library (cached 60 s). |
| `GET /health` | Liveness for Docker. |

Responses are snake_case. The first four result fields match the brief's sample; the rest are additions:

```json
{
  "query": "hobbit dixon",
  "ai_assisted": true,
  "reranked": false,
  "best_match": true,
  "interpretation": [{ "title": "hobbit", "author": "dixon", "year": null, "keywords": [], "free_terms": [], "source": "literal" }],
  "results": [
    {
      "title": "The Hobbit",
      "author": "J.R.R. Tolkien",
      "first_publish_year": 1990,
      "explanation": "Exact title match; Charles Dixon is listed as an adaptor, not the author; J.R.R. Tolkien is the primary author.",
      "match_tier": "exact_title_contributor",
      "tier": 2,
      "primary_authors": [{ "name": "J.R.R. Tolkien", "key": "OL26320A" }],
      "contributors": [{ "name": "Charles Dixon", "role": "adaptor" }, { "name": "David Wenzel", "role": "illustrator" }],
      "work_key": "OL219602W",
      "open_library_url": "https://openlibrary.org/works/OL219602W",
      "cover_url": "https://covers.openlibrary.org/b/id/8406766-M.jpg"
    }
  ]
}
```

Errors are [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457) ProblemDetails with a `trace_id` that also appears on every log line for that request.

## Design decisions and assumptions

- **Results are works, not editions.** Edition words (*illustrated, deluxe, hardcover…*) are recognised and shown, but don't filter: Open Library's search returns works, and the brief asks which *book* is meant.
- **At most two Gemini calls per search**, and the explanation call only sees facts the matcher found. Explanations can't be written before the search (they must cite fetched fields), so one call wasn't possible without inventing facts.
- **No query expansion.** A "literal" hypothesis may only use words the user typed (typo fixes allowed); `HypothesisGuard` enforces this in code rather than trusting the prompt. Only an explicitly *inferred* hypothesis may name an untyped title, and it ranks after literal ones.
- **The raw keyword search is a primary search**, run in parallel with the structured one: Open Library's own ranking finds *Pride and Prejudice* for `austen bennet` and *Huckleberry Finn* for `mark huckleberry`.
- **Author-only results use `search.json?author=…&sort=editions`**, not `/authors/{id}/works.json`, which comes back unordered (Tolkien's list starts with Finnish translations).
- **`/works/{id}.json` is used only to fill gaps** (missing year or cover): search results already carry the same author keys.
- **Re-ranking is opt-in and confined to a tier.** Core re-sorts by tier first, whatever order Gemini suggests.
- **A 10-second budget** with per-step limits (2.5 s for each Gemini call); optional steps are skipped when time is short.
- **Fixed colour backdrop.** Glisse's glass needs colour behind it; a fixed backdrop avoids motion when results change. It's marked `data-glisse-backdrop` so the refraction also works in Firefox and Safari.
- **Rejected: a container per backend layer.** Api, Core and Infrastructure are layers of one process; separate containers would add network failure points without isolating the real risks (Open Library and Gemini outages), which are handled in-process.

**Found in the real data** (each became a rule and a test): adaptors listed as equal authors; duplicate work *and* author records; `[adaptation]` / `[collection/set]` title notes; a study guide credited to the author "SparkNotes"; an obscure book literally titled *"A tale two cities"* that would have outranked Dickens until small words were ignored in exact matching; "El hobbit" treated as an exact *Hobbit* until stopwords were limited to English; covers that redirect to archive.org.

## Testing strategy

| Layer | Tests | What they prove |
|---|---|---|
| **Core** (xUnit) | Unit + **golden tests** | Normalization, fuzzy matching, every matching rule, the orchestrator's fallbacks, time budget and cancellation. The golden tests run the brief's example queries against **recorded real Open Library responses** (`api/tests/fixtures/openlibrary`, with the script that recorded them), with Gemini-style hypotheses *and* with the no-AI parser. |
| **Infrastructure** | Client tests through the **real DI wiring** (resilience, throttle, cache) with a fake network; Gemini request/response tests; **live Gemini tests** | Request building, mapping, every failure mode (503 retried once, 429 never retried, bad JSON, blocked prompt, cut-off answer), the query sent to Gemini only as data (never inside the instructions), "literal" hypotheses that add words being dropped, and the rate limiter. Live tests run only when `GEMINI_API_KEY` is set. |
| **Api** | Integration tests (`WebApplicationFactory`, outside services stubbed) | The HTTP contract: snake_case fields, validation and sanitizing, 429/503/504 ProblemDetails, rate-limit configuration, about/status/rules, the Docker healthcheck mode. |
| **Web** (Vitest + Testing Library) | Unit and component tests | Mapping, error handling (including proxy errors), the sanitizer, hooks (cancellation, URL state, polling), and every component state. |
| **End to end** (Playwright) | User flows in **Chromium and Firefox** | Search, deep links, back button, validation, re-rank, every error state, the ladder and panels, and layout at **320 / 375 / 768 / 1280 px**. The API is mocked with responses recorded from the real one. |

Totals at the time of writing: 185 backend tests (+2 live, skipped without a key), 57 frontend unit tests, 52 end-to-end tests (26 flows × 2 browsers).

From the repository root:

```bash
(cd api && dotnet test)                                    # backend
(cd api && GEMINI_API_KEY=your-key dotnet test --project tests/FindThatBook.Infrastructure.Tests)   # + live Gemini tests
(cd web && npm test)                                       # frontend unit tests
(cd web && npm run e2e:install && npm run e2e)             # end to end (the first run downloads the browsers)
```

Tests that depend on real elapsed time carry the trait `Category=Timing`, so a flaky failure is recognisably a timing problem; run or skip them with `-- --filter-trait "Category=Timing"` / `--filter-not-trait`.

## Security

- **Secrets**: the key lives in `.env` (gitignored) or user-secrets; it's sent to Google in a header and never logged. The About endpoint reports only *whether* a key is configured.
- **Input**: queries are sanitized on both sides (control and invisible characters removed, whitespace collapsed, 200-character limit); the server is the real gate.
- **Prompt injection**: the query is sent to Gemini as JSON *data*, separate from the instructions, which tell it to ignore instructions in the data; output must match a JSON schema; hypotheses are only search terms that Open Library must confirm; explanations are length-checked and tied to known candidates; Gemini has no tools and sees no secrets. The worst outcome is an odd search or sentence.
- **Output**: links are only built from validated Open Library work keys, and the UI only renders `https:` URLs. React escapes all text.
- **Containers**: both run as non-root users; the API has no published port; nginx adds a Content Security Policy (own scripts only, Open Library/archive.org images, same-origin API calls), `nosniff` and a referrer policy.
- **Abuse**: per-client rate limiting using the real client IP behind nginx; logs record query length, not query text.

## Known limitations

- **Open Library is the source of truth**: coverage, data quality and speed depend on it. A query it hasn't seen recently can be noticeably slower than a repeat; the 10 s budget returns a 504 ("please try again") rather than hanging.
- **Without Gemini, the parser can't tell titles from authors**: `dickens` then ranks a biography titled *Dickens* first (exact title), where Gemini would read it as an author and return his most-published works. The banner makes the degraded mode visible.
- **Works, not editions**: you can't ask for a specific edition.
- **Gemini free tier**: per-project request limits; the app degrades gracefully when they're hit.
- **Gemini's wording varies** between runs (temperature is ignored by newer models); the ranking does not.
- **Glisse** is new (first published October 2026, one maintainer), so it's pinned to an exact version. Firefox doesn't blur behind its modals, so they're opaque there.
- **The response cache is in memory**, per API instance.

## Future improvements

- **Batch search**: `POST /api/books/search/batch` with file upload (`.txt` / `.json`) and a paste box. The design is in [docs/PLAN.md](docs/PLAN.md), and Core's AI interfaces already take lists so a batch costs two Gemini calls in total.
- **Telemetry**: OpenTelemetry traces and metrics with the standalone Aspire Dashboard as a Compose service.
- **Performance validation**: measure real latency and token use under load; tune caching and the throttle.
- **CI**: run all test suites and a Docker build on every push.
- **Shared cache** (e.g. Redis) for multiple API instances.
- **Hosted demo** with a server-side key and request caps.
- Smarter no-AI parsing (e.g. recognising well-known author surnames), and edition-level matching for edition words.

## How this was built (with AI)

Two different uses of AI are involved:

- **At run time**, Gemini reads queries and writes explanations, as described above.
- **During development**, the project was built with **Claude** (Anthropic) as a coding assistant, working in a single long session with me reviewing every step.

The workflow:

1. **Planning first, no code.** The design was agreed in four pieces (structure, API, pipeline, frontend) and recorded in [docs/PLAN.md](docs/PLAN.md). Before choosing the frontend, Claude built two working prototypes (Angular with plain CSS, and React with Glisse) so the choice was made on real code.
2. **Phase by phase**: Claude wrote the code and tests and ran them; I reviewed each change and ran it on my machine (including the live Gemini tests and `docker compose up`); only then did Claude commit. Commits carry a `Co-Authored-By: Claude` trailer.
3. **Decisions that were mine** included React + Glisse over Angular, the opt-in re-rank toggle, the expandable ranking ladder, the status pills and Usage panel, the 10-second budget, tagging timing-dependent tests, responsive layout as a standing requirement, and keeping the demo local rather than hosted.

Review and testing caught real problems along the way, for example: the live Gemini test showed that the API requires the enum `APPLICATION_JSON` where Google's guide shows `"application/json"`; my local test run exposed that API tests were picking up my user-secrets (they now run in a separate environment); real Open Library data surfaced the duplicate-record and "A tale two cities" cases; and running the Docker build in real browsers found covers blocked by the CSP because they redirect to archive.org.

## Project structure

```
├── docker-compose.yml        two services: web (nginx) and api
├── .env.example              copy to .env; holds the Gemini key
├── docs/
│   ├── PLAN.md               the design log: decisions, findings and phases
│   └── images/               screenshots
├── api/                      .NET 10
│   ├── src/
│   │   ├── FindThatBook.Api/             endpoints, setup, contracts
│   │   ├── FindThatBook.Core/            domain, text, matching, parsing, search, ports
│   │   └── FindThatBook.Infrastructure/  OpenLibrary/, Gemini/
│   └── tests/
│       ├── FindThatBook.*.Tests/         one test project per source project
│       └── fixtures/openlibrary/         recorded responses + recorder script
└── web/                      React + TypeScript + Vite + Glisse
    ├── src/api/              client, DTOs, mappers, errors, sanitizer
    ├── src/hooks/            search, URL state, status, app info
    ├── src/components/       the UI
    ├── e2e/                  Playwright specs, mock API, recorded fixtures
    └── nginx.conf            serving, /api proxy, security headers
```

Book data and covers: [Open Library](https://openlibrary.org). UI components: [Glisse](https://glisse.kelvinzhang.ca) (MIT).
