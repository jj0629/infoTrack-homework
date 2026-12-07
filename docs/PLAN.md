# Find That Book — Implementation Plan

Living plan recorded from planning sessions. Each piece follows the cadence:
**plan → code → review (Justin) → commit (Claude, with Co-Authored-By trailer)**, all on `main`.

**Planning complete — no code until Justin approves this plan (Phase 0).**

Status: Piece 1 (structure) ✅ agreed · Piece 2 (API) ✅ agreed (+`rerank` param) · Piece 3 (pipeline/matching) ✅ agreed · Piece 4 (frontend) ✅ agreed

---

## 0. Ground rules & environment

- Backend: **.NET 10** (confirmed acceptable by InfoTrack contact; brief says .NET 8).
- Frontend: **React + TypeScript (Vite) with Glisse** for Liquid Glass visuals. Originally Angular; switched after comparing working prototypes of both (see section 4).
- AI: **Gemini** (brief's default — no README justification needed). Key via .NET user-secrets locally, `GEMINI_API_KEY` env var in Docker. Never committed.
- Local tooling confirmed on Justin's machine: dotnet 10.0.115, node v22.22.1, docker compose v5.5.1. Node 22.22.1 satisfies Vite 8 / Vitest / Playwright (Angular 22 would have needed ≥22.22.3; moot now).
- Delivery: source + `docker compose up`. **No hosting.** Interviewers bring their own Gemini key (the brief expects this).
- Baseline resilience: (A) key via `.env` + README instructions, (C) degraded mode that works without Gemini.

## 1. Structure (agreed)

```
infoTrack-homework/
├── README.md
├── docker-compose.yml
├── .env.example                  # GEMINI_API_KEY=
├── docs/PLAN.md
├── api/
│   ├── FindThatBook.slnx
│   ├── Directory.Build.props     # nullable, warnings-as-errors
│   ├── Directory.Packages.props  # central package versions
│   ├── Dockerfile
│   ├── src/
│   │   ├── FindThatBook.Api/             # endpoints, DI, config, ProblemDetails, OpenAPI, /health
│   │   ├── FindThatBook.Core/            # domain, normalization, matching, orchestration, fallbacks
│   │   └── FindThatBook.Infrastructure/  # Open Library client, Gemini client + prompts
│   └── tests/
│       ├── FindThatBook.Api.Tests/             # WebApplicationFactory, fakes, contract/errors/fallback
│       ├── FindThatBook.Core.Tests/            # normalization, matching tiers, orchestration
│       └── FindThatBook.Infrastructure.Tests/  # parsing recorded OL/Gemini JSON fixtures
└── web/                          # React + TS + Vite + Glisse
    ├── Dockerfile                # build with Vite → nginx
    ├── nginx.conf                # serves SPA, proxies /api → api container
    ├── e2e/                      # Playwright, API mocked via route interception
    └── src/...
```

- Dependency direction: **Api → Infrastructure → Core**; Core depends on nothing.
- Core defines interfaces: `IQueryExtractor`, `IBookCatalog`, `IExplanationWriter`.
- **Core** owns: domain models, normalization, search planning, de-dup, primary/contributor resolution, tier classification + ranking, the **fallback query parser** and **template explanation writer** (pure logic), and the orchestrator that decides when to fall back.
- **Infrastructure** owns: Open Library HTTP client, Gemini HTTP client, Gemini prompts, resilience policies.
- Test libs: xUnit, NSubstitute; **no FluentAssertions** (v8 license change).
- Frontend tests: Vitest + React Testing Library for units; Playwright for E2E user flows with mocked API.
- Containers: **two** — `web` (nginx) and `api`. API exposes `/health`; compose healthcheck gates `web`.
- Rejected: one container per backend project. They are in-process layers, not services; splitting adds network failure points and doesn't help with external outages. Resilience is handled in-process.
- Dev: Vite dev-server proxy for `/api` → no CORS. Docker: nginx proxy → same origin.

## 2. API design (agreed)

Decided:
- **Minimal APIs**, one endpoint group.
- `GET /api/books/search?q=...&rerank=false` — search (GET: it's a read; bookmarkable/cacheable).
- `GET /health` — compose healthcheck (liveness only).
- `GET /api/status` — dependency status for the UI (API / Gemini / Open Library).
- `GET /api/about` — app version, Gemini model + availability, limits (query length, results cap, rate limit, batch caps).
- `GET /api/ranking-rules` — tier definitions from Core. `GET /openapi/v1.json` + interactive docs UI in Development.
- **snake_case JSON** globally, to match the brief's sample (`title`, `author`, `first_publish_year`, `explanation` + additive fields).
- Response shape: `query`, `ai_assisted`, `interpretation` (hypotheses used), `results[]` with `title`, `author`, `first_publish_year`, `explanation`, `match_tier`, `primary_authors[{name,key}]`, `contributors[]`, `work_key`, `open_library_url`, `cover_url`.
- Errors as ProblemDetails: `400` invalid `q` (blank / >200 chars); `200` + empty `results` for no matches; `200` degraded when Gemini fails; `503` when Open Library fails; `500` generic with trace id, no stack trace.
- CancellationToken threaded end to end. **Overall search budget: 10 s** (configurable), with time-aware degradation instead of one hard cutoff:
  - Gemini extract: ≤ ~2.5 s, else fallback parser (search continues).
  - Open Library searches (parallel): remaining time; if they can't finish → **504** "Search took too long, please try again" (Open Library usually finishes and caches the query, so a retry is fast).
  - Extra search rounds, edition roles, gap-fill: only if ≥ ~1.5 s remains; otherwise skipped (slightly less refined results).
  - Gemini explain: remaining time, ≤ ~2.5 s, else templates.
  - Open Library attempt timeout lowered to 7 s to fit.
- **Endpoint rate limiting**: ASP.NET built-in limiter, per client IP, **configurable at startup** (`RateLimiting:Enabled`, `PermitLimit`, `WindowSeconds`; env overrides in compose). Set high for the demo. Returns `429` ProblemDetails. Use forwarded-headers middleware so the client IP behind nginx is correct.

- **`ai_assisted`** (single top-level boolean): `true` only if Gemini did both extraction and explanations; `false` if any step fell back (incl. a single explanation failing validation). Which step fell back is recorded in logs, not the response. Explanations never contain system-status text; they stay grounded "why this book" sentences (template versions when degraded). UI shows a banner when `false`.
- **Telemetry, Level 1 (core build)**: built-in `ILogger`, JSON console output in Docker; one summary line per request (status, total ms, fallback used); one line per pipeline step (ms, Gemini token counts); Warning on fallback, Error on OL failure/unhandled; trace id on every log line and every ProblemDetails; API key sent via header, never logged.
- **Telemetry, Level 2 (stretch)**: OpenTelemetry traces + metrics, standalone Aspire Dashboard container in compose (`localhost:18888`).
- **Batch (stretch)**: Core interfaces accept lists from day one. Endpoint later: `POST /api/books/search/batch` `{ "queries": [...] }`, cap ~10, one Gemini extract + one Gemini explain call per batch, per-item status (partial failure doesn't fail the batch), batch of N consumes N rate-limit permits. Large/async batches → future work.

## 3. Pipeline & matching (agreed)

**Rule: Gemini understands the query and phrases explanations; Core decides the answer.** Max **two Gemini calls per search** (or per batch).

### Findings from real Open Library data (drive the design; good presentation material)
1. **`works.authors` carries no roles.** `OL219602W` (Hobbit graphic-novel adaptation) lists Dixon, Deming, Tolkien as equal authors, Dixon first. Roles exist only on **edition** records (`contributors[{role,name}]`, `by_statement`: "adapted by Charles Dixon…"). Following the brief literally cannot produce its own "Dixon listed as adaptor" example.
2. **`/authors/{id}/works.json` is unordered** (Tolkien: 367 works, Finnish translations first). Author-only fallback uses `search.json?author_key=…&sort=editions` instead.
3. **Raw `q=` search handles ambiguous queries well**: `mark huckleberry` → Adventures of Huckleberry Finn; `austen bennet` → Pride and Prejudice. So the raw query is a primary search, not a last resort.
4. Search `author_key` equals the work record's `authors`; search `first_publish_year` (1937) is better than work `first_publish_date` ("January 1938").

### Order of execution
1. **Api**: validate input (and `rerank` flag).
2. **Gemini EXTRACT** → up to 3 ranked hypotheses (schema-enforced JSON). Fails → Core fallback parser (same shape).
3. **Search plan (Core) / execution (Infrastructure)**:
   - Parallel: structured search from top literal hypothesis (`title=&author=`) + raw `q=` search with the original query. Merge.
   - If no candidate at tier ≤ 3: remaining hypotheses (inferred last).
   - Still no title match but author known: author-only fallback via `author_key` sorted by editions.
   - `search.json` always with `fields=key,title,subtitle,author_key,author_name,first_publish_year,cover_i,edition_count`.
   - Final top 5: **check `/works/{id}.json`, used only to fill gaps** (missing year/cover/subtitle), cached.
   - Multi-author works in top 5: `/works/{id}/editions.json?limit=5` for contributor roles.
   - Open Library fails → **503**.
4. **Core**: normalize, merge duplicate records (same title key, fewer editions, every author also on the other work), resolve primary vs contributor, assign tier, order, top 5, build match facts.
5. **Gemini EXPLAIN** (one batched call; also re-ranks within tier if `rerank=true`). Output validated per item; failures → Core template explanations for those items.
6. **Api**: return results + `ai_assisted`.

### More findings from the golden tests (Phase 2)
5. **Duplicate author records**: a second "A Tale Of Two Cities" is filed under a different "Charles Dickens" author key. Authors count as the same person if their keys **or** normalized names match (used for duplicate merging and primary resolution).
6. **Obscure exact-title books**: a one-edition 1977 book is literally titled "A tale two cities". **Exact title = same significant words in order (stopwords ignored)**, so Dickens's "A Tale of Two Cities" is also exact, and wins on editions (2,059 vs 1). Tier 3 example changed to `huckleberry twain`.
7. **Translations**: stopwords are **English only**; otherwise "El hobbit" became an exact "Hobbit".
8. **Study guides by author**: a "A Tale of Two Cities" is credited to the author "SparkNotes". Variant detection also checks author names for study-guide publishers.
9. **Keyword-search noise**: works with no connection to the query (e.g. "American Film" for `hobbit dickens`) are dropped; author-only results require the author to actually match (drops "The Moonstone" from a Dickens search).

### Findings from Phase 3a (live Open Library)
10. **Latency (corrected in Phase 4b)**: Claude's sandbox measured some Open Library requests at ~7.2 s, but those turned out to be its own egress proxy dropping connections (same ~7.2 s signature, "connection reset" from another HTTP stack). Open Library itself answered in 0.3–0.6 s. Real-world latency is **to be measured on Justin's machine**. The 10 s budget, 7 s attempt timeout, parallel first-round searches and response cache stay as safety margins. Repeat searches are served from our cache in ~5 ms.
11. Edition "by" statements aren't always English (e.g. romanized Chinese "Ralph Mowat gai xie"); the parser only reads English role phrases and never guesses.

### Hypotheses (no expansion)
- **Literal**: only words from the query; may classify tokens and fix obvious typos; **never adds title words**.
- **Inferred**: only when the title is absent (character hints). Flagged, searched last, kept only if Open Library confirms, explanation says it was inferred.
- Edition descriptors (illustrated, deluxe, hardcover…) → `keywords`; not used for work-level ranking (README notes why).

### Primary vs contributor resolution
1. Group candidates by normalized main title; **canonical work = most editions** (The Hobbit → `OL27482W`, 482 editions, Tolkien only).
2. In other works with that title: authors also on the canonical work = **primary**; the rest = **contributors**.
3. Edition role data supplies wording ("Dixon listed as adaptor", "Wenzel listed as illustrator").
4. Single-author works: that author is primary.

### Normalization (Core, both sides)
- Text: Unicode decompose + strip accents, lowercase, `&`→`and`, drop apostrophes/periods, other punctuation → space, collapse whitespace. English stopword list.
- Titles: ignore leading article (the/a/an); compare **main title** (before `:` `;` ` / ` `, or `).
  - **Exact**: same significant words in the same order (stopwords ignored, one-letter typo per word allowed), against the full or main title.
  - **Near**: every significant query title token present in candidate title, one-letter typo tolerance for tokens ≥ 5 chars.
- Authors: collapse initials (`J. R. R.` → `jrr`); match when query name tokens ⊆ candidate name tokens.

### Tiers (agreed, extends the brief)
| Tier | Rule |
|---|---|
| 1 | Exact title + primary author (or no author given) |
| 2 | Exact title + contributor-only author |
| 3 | Near title + author match (or no author given) |
| 4 | Author-only: top works by edition count |
| 5 | Weak: keyword-only hits, or title match with conflicting author |

Within-tier order (sort-key priority): literal before inferred → query year matches `first_publish_year` → collections/adaptations/study guides last → edition count desc. (Variants sort before edition count so a many-edition box set can't outrank a single novel.)

### Optional AI re-ranking (agreed: user toggle)
- `GET /api/books/search?q=…&rerank=true`, **default false**.
- Folded into the EXPLAIN call (no extra Gemini call). May only reorder **within a tier**; Core enforces this by re-sorting on (tier, Gemini order) and ignoring anything else.
- If Gemini fails, re-rank silently doesn't happen, `ai_assisted=false`; response echoes whether re-ranking was applied (`reranked: true|false`).
- UI toggle with a description and a warning (less predictable/repeatable ordering; uses AI quota).

### Gemini
- Model configurable via `Gemini:Model`; default **`gemini-3.5-flash-lite`** (Google's recommendation for new projects; thinking defaults to minimal) — confirm free-tier availability in Phase 9. `thinkingConfig.thinkingLevel = MINIMAL`, temperature 0 (ignored by 3.6 Flash and newer).
- **API changes found in Phase 3b** (checked against current docs): structured output uses `generationConfig.responseFormat.text { mimeType: "application/json", schema }` — `responseSchema` is deprecated; Gemini 3 thinking uses `thinkingLevel` (MINIMAL/LOW/MEDIUM/HIGH); usage reports `thoughtsTokenCount`.
- **Live-verified** (Justin's key, `gemini-3.5-flash-lite`): `responseFormat.text.mimeType` must be the enum name **`APPLICATION_JSON`** — the guide's example string `"application/json"` is rejected with a 400. Error responses now include Google's own message (never the key), which is how this was found.
- **No retry on 429** (wastes quota; fallback is instant); one retry on network errors, timeouts and 5xx.
- **No-expansion enforced in Core** (`HypothesisGuard`), not just the prompt: a literal hypothesis containing words the user didn't type (beyond one-letter typo fixes), or a year they didn't type, is dropped. Max 3 hypotheses, max 1 inferred, and the inferred one always keeps its slot.
- **Status probes** (Phase 4b): Open Library = one tiny uncached search (`q=hobbit&limit=1`; `q=the` is rejected with 422); Gemini = `models.get` for the configured model (checks key + model, no generation quota). Own HttpClients, 3 s timeout, no retry; results cached 60 s.
- Every explanation is checked (one line, ≤ 40 words / 300 chars, no markdown or links, known id, once); failures fall back to the template per candidate.
- Live tests (`LiveGeminiTests`) run only when `GEMINI_API_KEY` is set in the environment.
- **Plain typed HttpClient** (no SDK); key in `x-goog-api-key` header.
- EXTRACT prompt: ≤3 hypotheses `{title, author, year, keywords[], kind}`; literal/inferred rules above.
- EXPLAIN prompt: input = Core facts per candidate with ids; one sentence ≤ 30 words each, only given facts, state match reason, primary author, contributors with roles; validate ids, non-empty, length.

### Fallback parser (no Gemini)
Extract 4-digit year, drop edition descriptor words, remaining tokens → keyword hypothesis → raw `q=` search. After search, Core attributes query tokens to author name vs title to classify tiers.

### Rate limits & efficiency
- **Open Library is the binding constraint**: 1 req/s unidentified, 3 req/s with User-Agent + contact email.
  - Identifying User-Agent (configurable contact email); client-side throttle 3 req/s; in-memory cache for work/edition records.
  - Typical 2–4 search/edition calls + gap-fill work lookups (cached).
- **Gemini**: limits per project, RPD resets midnight Pacific, check AI Studio. 429 → fallback.
- ~1,200 input + ~350 output tokens per search; RPM/RPD bind long before TPM.
- Log per-step timings and Gemini `usageMetadata`.

### Tests (Core/Infrastructure)
Tests that depend on real elapsed time (delays, timeouts, rate limits) carry `[Trait("Category", "Timing")]`, so a flaky failure is recognisable as timing-related and the group can be run or excluded with `--filter-trait` / `--filter-not-trait "Category=Timing"`.

Golden cases from the brief against **recorded real Open Library JSON**: `dickens`, `tale two cities`, `tolkien hobbit illustrated deluxe 1937`, `mark huckleberry`, `austen bennet`, `twilight meyer`, plus `hobbit dixon` (tier 2) and `hobbit dickens` (tier 5).

## 4. Frontend (agreed)

### Decision: React + Glisse (agreed)
- Built two throwaway working prototypes with identical mock data: Angular 22 + plain CSS, and React 19 + Glisse 1.0.2. Chose **Glisse** for the striking Liquid Glass look; effort is acceptable.
- Glisse facts: `glisse` on npm, MIT, React ≥18 peer, ~30 components (Button, SearchField, Switch, Glass, Modal, Dialog, Spinner, …), styles ship with components, handles dark mode + reduced motion/transparency/increased contrast itself. ~90 KB gz JS + 25 KB gz CSS. First published Oct 2026, single maintainer.
- Risk mitigations: **pin exact version** (`1.0.2`); keep Glisse usage in our own small components so it could be swapped; demo in Chromium (full refraction); other browsers degrade to frost without bend.
- Glisse rules we must follow (from its agent skill): glass needs a colourful backdrop marked `data-glisse-backdrop`; backdrop images must be CORS-enabled with `crossOrigin="anonymous"` (verified: `covers.openlibrary.org` sends `access-control-allow-origin: *`); `onValueChange`/`onCheckedChange` instead of `onChange`; `Modal` for panels, `Dialog` only for short questions; `variant="filled"` for the primary action; theme via `--lg-*` custom properties; no manual z-index on overlays.
- Glisse's agent skill used as reference during implementation; not vendored into the repo.
- Justin's background is Angular: implementation will explain React idioms as they come up (hooks, effects, state) so every line can be defended.

### Phase 5 decisions (foundation)
- Template choices kept: **oxlint** (instead of ESLint) and **TypeScript 7**; `strict` turned on explicitly.
- `src/api/`: `dto.ts` (API snake_case, read only by mappers) → `mappers.ts` → `models.ts` (camelCase). One `AppError` (validation / rateLimited / unavailable / timeout / network / unknown + trace id) with user-ready messages. Links only kept if https.
- `ApiClient` provided through React Context (React's DI), so tests inject a fake.
- Hooks: `useBookSearch` (derives idle/loading during render, stores only settled results; aborts the previous request), `useUrlState` (`useSyncExternalStore` over the URL; back/forward work), `useServiceStatus` (on load, every 60 s, on tab focus), `useAppInfo` (about + rules once).
- Frontend sanitizer mirrors the server's exactly (whitespace → space, drop control/format chars, collapse).

### Phase 6a decisions (UI)
- Components: `Backdrop`, `TopBar` (status pills incl. a neutral "Checking…"), `SearchHero` (draft state; remounted via `key={query}` when the URL changes), `ResultsSection` (idle / loading / error / empty / results), `ResultCard`, `InterpretationBar`, `RankingRulesModal` (ladder from `/api/ranking-rules`, opens at the clicked tier, examples are clickable searches), `UsageModal` / `AboutModal` (values from `/api/about`).
- Tier labels on result cards come from `/api/ranking-rules` (no duplicated strings).
- Rate-limit errors count down `Retry-After` before re-enabling "Try again".
- **Proxy errors**: a 5xx without our ProblemDetails (Vite in dev, nginx in Docker, API down) is shown as "can't reach the server", not "something went wrong".
- jsdom stand-ins for Glisse in unit tests (ResizeObserver, canvas, matchMedia, pointer capture, dialog); real rendering is covered by Playwright in 6b.

### Phase 6b decisions (end-to-end tests)
- Playwright, **Chromium + Firefox**, against the Vite dev server (started by Playwright). The API is mocked per test (`e2e/support/mockApi.ts`) with **real responses recorded from the running API** (`e2e/fixtures/`); covers are blocked so tests never touch the internet.
- Specs: `search` (chips, typing, deep link, back button, validation, empty, re-rank, interpretation), `errors` (503 + retry, 504, 429 countdown, API unreachable, no-AI banner), `panels` (tier badge → ladder, expand + try example, usage, about), `responsive` (320 / 375 / 768 / 1280 px: no sideways scroll, nothing escapes its panel, modal fits).
- Found by the tests: two buttons named "Close" in the About modal (Glisse's ✕ plus ours) → ours is now "Done".
- Known no-AI limitation (for README): without Gemini, `dickens` ranks a biography titled "Dickens" first (exact title); with Gemini it's read as an author.

### Carried in from earlier pieces
- User-viewable **ranking rules** (modal), re-rank toggle with description + warning, `ai_assisted=false` banner, trace id on error messages.

### Details (agreed)
- Screens: search page with SearchField + primary Button (loading state), example query chips from the brief, re-rank Switch, interpretation bar, result cards (cover, title, year, primary authors, contributors with roles, tier badge, explanation, Open Library link), "Best match" only for tier 1–2 else "Possible matches".
- States: idle, loading (cancel in-flight on new search), empty, degraded banner, 400 inline, 429, 503/500 with trace id.
- **Search state in URL (agreed): `?q=&rerank=`, no React Router**; small hook over `URLSearchParams` + `history` + `popstate` (single page, modal for rules).
- **Data fetching (agreed): our own `useBookSearch` hook** (fetch + AbortController), no TanStack Query.
- **Example chips (agreed)**: run a real search for that query (prototype mock returned the same data for every query).
- **Backdrop (agreed): fixed colour blobs**, as in the prototype; static, so there's no distracting motion when results change.
- **Ranking rules (agreed): expandable "ladder"** in a Glisse `Modal`. Five descending steps (tier, label, example query); each step is a button (`aria-expanded`) that expands to show the full rule, Title/Author requirement pills, and an example query → result. Tier badge on a result opens the modal with that step expanded and marked "This result". "Within a tier" strip at the bottom. Content served by `GET /api/ranking-rules` from Core's tier definitions. Expand animation off under reduced motion.
- **Top bar (agreed)**: service status pills **API / Gemini / Open Library** (green "Live" / red "No connection"), plus **Usage & limits** and **About** buttons.
  - Backend: `GET /api/status` → `{ api, gemini, open_library, checked_at }`. Separate from `/health` (container liveness must not depend on third parties). Gemini status is passive by default: key configured? + outcome of recent calls (circuit-breaker state); optional cheap active probe (`models.get`) cached ~60 s, so status checks don't burn generation quota. Open Library: lightweight probe, cached.
  - Frontend: poll every ~60 s and on window focus; API unreachable → "API: No connection" and Search disabled with a message.
- **Usage & limits modal (agreed)**: query length, max results, rate limit, works-not-editions, Open Library coverage, AI fallback behaviour, re-rank caveat, batch/file limits. Numbers come from the API (`GET /api/about` → `limits`) so the modal always matches server config.
- **About modal (agreed)**: one-line purpose, 3-step "Understand → Search → Rank & explain" strip, tech stack, live Gemini model name + availability (from `GET /api/about`), AI transparency (built with Claude as coding assistant, every line reviewed by Justin), credits (Open Library, Glisse MIT), author line: **Justin Neft** + link to the GitHub repo (https://github.com/jj0629/infoTrack-homework).
- **Responsive layout (standing requirement, applies to every UI change)**: must work from **320 px to wide desktop** with no horizontal scrolling and nothing escaping its container. Below 600 px: search button wraps under the field at full width, status pills collapse to dot + name (state kept for screen readers), result cards stack cover above text, modals fit the viewport. Flex/grid children get `min-width: 0`. Verified by Playwright at **320, 375, 768 and 1280 px** (asserts `scrollWidth == viewport width` and key controls inside their panels), in Chromium and Firefox. Found in prototype review: Search button escaped the hero pane on narrow windows.
- **Degraded banner**: tinted glass banner above results when `ai_assisted=false`.
- **Firefox finding**: Firefox doesn't blur the page behind Glisse's `Modal` (Chromium does), so page text bled through. Fix: Firefox-only `@supports (-moz-appearance: none)` rule making the modal surface opaque. Backdrop refraction itself works in Firefox/Safari because the backdrop is marked `data-glisse-backdrop`. Playwright E2E to run in **Chromium and Firefox**.
- **Sanitizing (agreed)**: frontend = UX (trim, collapse spaces, strip control chars, 200-char cap + counter, disable empty submit, `URLSearchParams` encoding). Server = real gate (same rules + 400). React escaping; no `dangerouslySetInnerHTML`; links only from IDs matching `^OL\d+[WAM]$`. Prompt-injection mitigations documented in README: query as delimited data, schema-enforced output, hypotheses verified by Open Library, explanations length-checked and tied to candidate ids, Gemini has no tools/secrets; strip control chars server-side.
- **File upload + paste box (agreed, part of batch stretch)**: client-side parsing (`file.text()`), `.txt` one query per line, `.json` `["…"]` or `{"queries":[…]}`; ≤ 64 KB, ≤ 10 queries, each sanitized like the search box; preview list with per-line errors; "Search all" → `POST /api/books/search/batch`; results grouped per query.
- Structure: `src/api/` (client, snake_case API types, mappers to camelCase, error mapping), `src/features/search/`, `src/features/ranking/`, `src/components/`.
- Tests: Vitest + RTL (api mapping, sanitizer, result card, ladder expand, search page states); Playwright with `page.route` mocks (happy path, empty, 503 + trace id, degraded banner, rerank param, deep link, tier badge → ladder step expanded, example chip, status pills down/up, usage + about modals). **Chromium + Firefox.**

## Phase 7 decisions (Docker)
- **API image**: multi-stage (SDK restore → publish API only; ASP.NET runtime), runs as the non-root `app` user, port 8080. Healthcheck without curl: `dotnet FindThatBook.Api.dll --healthcheck` calls its own `/health` (Setup/HealthCheckCommand.cs).
- **Web image**: Node build stage (`npm ci`, type-check, bundle) → `nginx-unprivileged` (non-root). nginx serves the SPA (deep links fall back to index.html), proxies `/api` to `api:8080`, caches hashed assets for a year, and adds CSP / nosniff / referrer headers.
- **Compose**: `web` waits for `api` to be healthy. **The API has no published port**, so it's only reachable through nginx — which is what makes `ReverseProxy__TrustForwardedHeaders=true` safe. Settings come from `.env` (`GEMINI_API_KEY`, `GEMINI_MODEL`, `OPENLIBRARY_CONTACT_EMAIL`, rate limit, `WEB_PORT`).
- **Found by running the containers in real browsers**: `covers.openlibrary.org` often redirects to `archive.org` → CSP `img-src` now allows `archive.org`; cover `<img>`s no longer use `crossOrigin` (covers aren't glass backdrops, and the archive.org redirect sends no CORS headers, so it made covers fail).
- Verified: full `docker compose up --build` from scratch, API healthy before web starts, search through nginx, API unreachable from the host, both containers non-root, no CSP violations in Chromium or Firefox, Glisse glass active under the CSP. (Claude's sandbox needed a throwaway, uncommitted CA-trust tweak to reach nuget/npm through its proxy; not needed on a normal machine.)

## 5. Execution order (coding phase)

Each phase is one **plan → code → Justin reviews → Claude commits** cycle (a large phase may split into several commits). A minimal key setup (user-secrets) happens early, in Phase 3, for the live smoke test; Phase 9 is the full audit of everything outside the repo. Code is built and tested in Claude's cloud workspace before review (.NET 10 SDK, NuGet and npm are reachable there); Justin runs anything needing his Gemini key locally. Claude never sees the key.

| # | Phase | Contents | Done when |
|---|---|---|---|
| 0 | Repo foundation | Commit `docs/PLAN.md`; `.gitignore`, `.editorconfig`, `.env.example`, README skeleton | Plan reviewed and committed |
| 1 | Backend skeleton | `.slnx`, 3 src + 3 test projects, `Directory.Build.props`/`Directory.Packages.props`, minimal API host: `/health`, OpenAPI, ProblemDetails, snake_case JSON, JSON console logging, trace ids | `dotnet build` + smoke tests pass |
| 2 | Core: matching | Domain models, normalization, tier classification, ranking + tie-breakers, primary/contributor resolution, tier definitions (for `/api/ranking-rules`), fallback parser, template explanations | Golden tests from the brief pass against recorded Open Library JSON |
| 3 | Infrastructure | Open Library client (fields, User-Agent, 3 req/s throttle, cache, gap-fill works lookup, editions roles); Gemini client (extract + explain/rerank, schema output, minimal thinking, key in header); resilience policies; token/timing logging | Client tests against recorded fixtures pass; Justin runs one live smoke search with his key |
| 4 | Orchestration + API | Search orchestrator (fallbacks, `ai_assisted`, `reranked`), endpoints: search, ranking-rules, about, status; validation + sanitizing; configurable rate limiting; forwarded headers; request time budget | Integration tests (WebApplicationFactory + fakes) pass |
| 5 | Frontend foundation | Vite + React + TS, Glisse pinned `1.0.2`, dev proxy, API client + snake→camel mappers + error mapping, sanitizer, hooks: `useBookSearch`, `useUrlState`, `useServiceStatus` | Vitest unit tests pass |
| 6 | Frontend UI | Backdrop, top bar (status/usage/about), search hero, result cards + states, degraded banner, ladder modal, usage + about modals, responsive layout, Firefox modal fix | Playwright E2E (Chromium + Firefox, 4 viewport widths) pass |
| 7 | Docker | API + web Dockerfiles, `nginx.conf`, `docker-compose.yml`, healthchecks, env wiring | Justin runs `docker compose up` end to end with his key |
| 8 | README + polish | All required README sections, AI/key setup, security notes (prompt injection), testing strategy, design decisions (incl. data findings), future work | Final review |
| 9 | External configuration | Settings outside the repo, brought in line with the plan. **Done together in a live session**: Claude guides step by step while Justin performs each action (Claude has no access to his accounts): **Google AI Studio / Gemini**: confirm the chosen model is on the free tier, record its actual RPM/RPD from AI Studio's rate-limit page into config and the Usage modal, keep the project on the Free tier (no billing linked, so no charges), restrict the API key to the Generative Language API, note the free tier's data-use terms in the README. **Open Library**: contact email for the User-Agent set in `.env` (not committed). **Local machine**: key in .NET user-secrets for dev and in `.env` for Docker; demo rate-limit values set. **GitHub repo**: description, topics, README renders, About link correct. | `/api/status` shows Gemini Live and `/api/about` shows the real model and limits; following the README from a clean clone works |
| S1 | Stretch: batch | `POST /api/books/search/batch`, file upload + paste UI, tests | — |
| S2 | Stretch: telemetry L2 | OpenTelemetry + Aspire Dashboard container | — |
| S3 | Stretch: performance | Measure latency/token usage; tune caching/throttling | — |

## README must cover (from brief)
Setup & run, implementation overview, assumptions/design decisions, features, testing strategy, future improvements, Gemini key setup (AI Studio → Get API key → `.env` / user-secrets).

## Future improvements / backlog
- Performance validation: measure real latency and token usage under load; tune caching and throttling.
- Hosted live demo (e.g. Cloud Run) with server-side key and request caps — deliberately skipped.
