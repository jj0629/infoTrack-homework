# Find That Book: Design

This is the detailed design of Find That Book as built. It describes the system as it is now; the [README](../README.md) is the short version, and [PLAN.md](PLAN.md) is the original working plan, kept as written during development.

Every rule, number and default here was checked against the code at the time of writing. Where this document and the code disagree, the code wins and this document has a bug.

## Contents

1. [Overview and status](#1-overview-and-status)
2. [How the project was run](#2-how-the-project-was-run)
3. [Requirements traceability](#3-requirements-traceability)
4. [Architecture](#4-architecture)
5. [API contract](#5-api-contract)
6. [Configuration](#6-configuration)
7. [The search pipeline](#7-the-search-pipeline)
8. [Text normalization](#8-text-normalization)
9. [Matching and ranking](#9-matching-and-ranking)
10. [Gemini](#10-gemini)
11. [Open Library](#11-open-library)
12. [Explanations](#12-explanations)
13. [Status, health and logging](#13-status-health-and-logging)
14. [Frontend](#14-frontend)
15. [Docker](#15-docker)
16. [Security](#16-security)
17. [Testing](#17-testing)
18. [Findings log](#18-findings-log)
19. [Decision log](#19-decision-log)
20. [Phase history](#20-phase-history)
21. [Phase 9: external configuration checklist](#21-phase-9-external-configuration-checklist)
22. [Stretch goals](#22-stretch-goals)
23. [Known limitations](#23-known-limitations)

---

## 1. Overview and status

**What it does.** A user types whatever they remember about a book (title words, an author, a character, a year, edition words, in any order and with typos). The app returns up to five works from Open Library, ranked by a fixed matching hierarchy, each with a one-sentence explanation grounded in catalogue data.

**The central rule.** *Gemini understands the query and phrases the explanations; plain, tested code decides the answer.* Gemini never chooses which book wins. It proposes readings of the query (hypotheses) and writes sentences from facts that the matcher found. This keeps the ranking deterministic, explainable and testable without a network, and it means the app still works when Gemini doesn't.

**Stack.**

| Part | Choice |
|---|---|
| Backend | .NET 10 minimal API (SDK pinned by `api/global.json`: 10.0.100, roll forward to latest feature band) |
| Frontend | React 19 + TypeScript 7 (strict) + Vite 8, styled with Glisse 1.0.2 (Liquid Glass components) |
| AI | Gemini `gemini-3.5-flash-lite` through the REST API, no SDK |
| Book data | Open Library search, works and editions APIs |
| Tests | xUnit v3 + NSubstitute (backend), Vitest + React Testing Library (frontend units), Playwright on Chromium and Firefox (end to end) |
| Run | Docker Compose: `web` (nginx) and `api` |

**Status.**

| Phase | State |
|---|---|
| 0–7: plan, backend, Core, Infrastructure, API, frontend, end-to-end tests, Docker | Done |
| 8: README, this design document, agent skills | README done; this document and the skills in progress |
| 9: external configuration (AI Studio, key restrictions, Open Library contact, GitHub) | To be done together live; checklist in [section 21](#21-phase-9-external-configuration-checklist) |
| S1–S3: batch search, telemetry level 2, performance validation | Stretch goals; designs in [section 22](#22-stretch-goals) |

## 2. How the project was run

- **Plan first, no code.** The design was agreed in four pieces (structure, API, pipeline, frontend) before any code was written, and recorded in PLAN.md.
- **Cadence per phase:** plan → Claude writes code and tests and runs them → Justin reviews (and runs anything needing his Gemini key, plus Docker) → Claude commits. All work is on `main`. Commits carry a `Co-Authored-By: Claude` trailer. Justin pushes.
- **Justin must be able to defend every line.** React idioms are explained in comments for a reader coming from Angular (for example, `useEffect` cleanup compared with `switchMap`; `useState` compared with a signal).
- **Secrets.** Claude never sees the Gemini key. It lives in .NET user-secrets (development) or `.env` (Docker), both outside version control.
- **Environments.** Code was built and tested in Claude's cloud workspace (.NET 10 SDK, npm and NuGet reachable). Justin's machine: dotnet 10.0.115, Node 22.22.1, Docker Compose 5.5.1.
- **Standing requirements** that apply to every change: responsive from 320 px to wide desktop; Chromium and Firefox; timing-dependent tests tagged `Category=Timing`.

## 3. Requirements traceability

How each requirement from the brief is met, and where it's proven.

| Requirement | How it's met | Proven by |
|---|---|---|
| Accept messy queries (sparse, dense, noisy, ambiguous) | Gemini extraction into up to three hypotheses, the non-AI fallback parser, a raw keyword search run in parallel, typo-tolerant matching | Golden tests for every brief example, with and without AI |
| Use an LLM to extract title/author/keywords | `GeminiQueryExtractor` with a JSON schema; `HypothesisGuard` | `GeminiQueryExtractorTests`, `HypothesisGuardTests`, `LiveGeminiTests` |
| Search Open Library | `OpenLibraryClient` (search, works, editions) | `OpenLibraryClientTests` through the real DI wiring |
| Matching hierarchy (exact title + primary author, then contributor, then near, then author-only) | `TierClassifier`, `BookMatcher`; tiers 1–5 | `GoldenQueryTests`, `TierDefinitionsTests` |
| Distinguish primary authors from contributors | `WorkResolver` (canonical work by edition count) + edition roles | `WorkResolverTests`, golden `hobbit dixon` |
| Up to 5 results with explanations | `SearchSettings.MaxResults = 5`; Gemini explanations with template fallback | `Results_are_capped_and_ordered_by_tier`, `TemplateExplainerTests`, `GeminiExplanationWriterTests` |
| Response fields `title`, `author`, `first_publish_year`, `explanation` | First four fields of each result, snake_case | `SearchEndpointTests` |
| Handle failures gracefully | 400/429/503/504 ProblemDetails; Gemini failure degrades to fallbacks, never fails the search | `BookSearchServiceTests`, `SearchEndpointTests`, e2e `errors.spec.ts` |
| Frontend | React + Glisse UI with every state handled | Vitest component tests, Playwright |
| Docker | Two-container Compose setup | Run end to end on Justin's machine and in the sandbox |
| README sections (setup, overview, decisions, features, testing, future work, key setup) | README.md | Review |

## 4. Architecture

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

### 4.1 Projects

```
api/
├── FindThatBook.slnx
├── global.json                 SDK pin + Microsoft.Testing.Platform test runner
├── Directory.Build.props       net10.0, nullable, warnings as errors, code style enforced at build
├── Directory.Packages.props    central package versions
├── src/
│   ├── FindThatBook.Core/
│   │   ├── Domain/             CatalogWork, CatalogAuthor, EditionContributor, QueryHypothesis, MatchTier, TierDefinitions
│   │   ├── Text/               TextNormalizer, FuzzyMatch
│   │   ├── Matching/           WorkResolver, TierClassifier, BookMatcher, MatchFacts, Contributor, WorkVariant, TemplateExplainer
│   │   ├── Parsing/            QuerySanitizer, FallbackQueryParser, HypothesisGuard
│   │   ├── Ports/              IBookCatalog, IQueryExtractor, IExplanationWriter, IDependencyProbe (+ their exceptions)
│   │   └── Search/             BookSearchService, SearchSettings, SearchOutcome
│   ├── FindThatBook.Infrastructure/
│   │   ├── OpenLibrary/        Client, Mapper (+ ByStatementParser), Options, RateLimiter, Probe, Dtos
│   │   ├── Gemini/             Client, Prompts, QueryExtractor, ExplanationWriter, Options, Probe
│   │   └── DependencyInjection.cs
│   └── FindThatBook.Api/
│       ├── Program.cs          healthcheck mode, JSON, ProblemDetails, logging, middleware order
│       ├── Endpoints/          BookEndpoints
│       ├── Contracts/          response records + mapping
│       └── Setup/              ServiceSetup, options, StatusService, HealthCheckCommand
└── tests/
    ├── FindThatBook.Core.Tests/
    ├── FindThatBook.Infrastructure.Tests/
    ├── FindThatBook.Api.Tests/
    └── fixtures/openlibrary/   recorded Open Library responses + record_fixtures.py
```

### 4.2 Dependency rules

- **Api → Infrastructure → Core**; Api also uses Core directly. Core references no other solution project and nothing from ASP.NET Core (its only package is `Microsoft.Extensions.Logging.Abstractions`).
- Enforced by architecture tests: `Core_does_not_reference_other_solution_projects_or_aspnet` and `Infrastructure_does_not_reference_the_api_project`.
- Build settings: `TreatWarningsAsErrors` and `EnforceCodeStyleInBuild` for every project.

### 4.3 Ports

Core defines what it needs; Infrastructure provides it.

| Port | Methods | Failure contract | Implemented by |
|---|---|---|---|
| `IBookCatalog` | `SearchAsync(CatalogSearch)`, `GetWorkAsync(workKey)`, `GetEditionContributorsAsync(workKey)` | `CatalogUnavailableException` (→ 503 if it happens in the first search round) | `OpenLibraryClient` |
| `IQueryExtractor` | `ExtractAsync(queries[])` → one hypothesis list per query | `AiUnavailableException` (never fatal) | `GeminiQueryExtractor` |
| `IExplanationWriter` | `ExplainAsync(candidates[], rerank)` → explanations by id, optional preferred order | `AiUnavailableException` (never fatal) | `GeminiExplanationWriter` |
| `IDependencyProbe` | `Name`, `CheckAsync` → `Live` / `NoConnection` / `NotConfigured` | Never throws for an outage | `OpenLibraryProbe`, `GeminiProbe` |

The AI ports take **lists** so a future batch endpoint costs two Gemini calls in total, not two per query.

`CatalogSearch` is a record `(Title?, Author?, Query?, Sort)`: title and/or author for a structured search, or `Query` for a keyword search; `Sort` is `Relevance` or `Editions`.

### 4.4 Why one API container

The three backend projects are layers of one process, not services. Separate containers would add network hops and failure points without isolating the real risks (Open Library and Gemini outages), which are handled in-process with timeouts, retries, a circuit breaker and fallbacks.

## 5. API contract

All JSON is **snake_case**, including enum values (`exact_title_contributor`, `no_connection`). Every error is RFC 9457 ProblemDetails with a `trace_id` extension.

### 5.1 `GET /api/books/search`

| Parameter | Type | Rules |
|---|---|---|
| `q` | string | Required. Sanitized (section 16.2), then must be 1–200 characters. |
| `rerank` | bool | Optional, default `false`. Lets Gemini reorder within a tier. |

Rate-limited per client IP (section 6). Responses:

| Status | When | Body |
|---|---|---|
| 200 | Search finished, including with no results and including any AI fallback | `SearchResponse` |
| 400 | `q` empty after sanitizing, or longer than 200 characters | Validation ProblemDetails, `errors.q[0]` holds the message |
| 429 | Over the per-client limit | ProblemDetails "Too many searches" + `Retry-After` header (seconds) |
| 503 | Open Library failed during the first search round | ProblemDetails "Book search is temporarily unavailable" |
| 504 | The 10 s budget ran out before the catalogue answered | ProblemDetails "The search took too long" |
| 500 | Anything unexpected | ProblemDetails, no stack trace outside Development |

`SearchResponse`:

| Field | Meaning |
|---|---|
| `query` | The sanitized query actually searched |
| `ai_assisted` | `true` only if Gemini both understood the query and wrote **every** explanation; `false` if any step fell back |
| `reranked` | Whether a Gemini preferred order was applied |
| `best_match` | `true` when the first result is tier 1 or 2 (the UI shows "Best match", otherwise "Possible matches") |
| `interpretation[]` | The hypotheses used: `title`, `author`, `year`, `keywords` (edition words), `free_terms`, `source` (`literal` / `inferred`) |
| `results[]` | Up to 5, best first |

Each result:

| Field | Meaning |
|---|---|
| `title`, `author`, `first_publish_year`, `explanation` | The brief's four fields. `author` is the primary authors joined with ", ". |
| `subtitle` | When the catalogue has one |
| `match_tier`, `tier` | Tier key and number (1–5) |
| `primary_authors[]` | `{ name, key }` |
| `contributors[]` | `{ name, role }`; role may be null |
| `work_key` | Open Library work id, e.g. `OL27482W` |
| `open_library_url` | Built only when `work_key` matches `^OL\d+W$`, else null |
| `cover_url` | `https://covers.openlibrary.org/b/id/{cover}-M.jpg`, or null |

### 5.2 `GET /api/ranking-rules`

`{ tiers: [{ tier, key, label, description, example_query, example_outcome }], within_tier_order: [string] }`, served straight from `TierDefinitions` in Core. The UI's ladder and every tier label on result cards come from here, so the server is the only place tier text lives.

### 5.3 `GET /api/about`

`{ name, version, author, repository_url, ai: { provider, model, configured }, limits: { max_query_length, max_results, search_budget_seconds, rate_limit: { enabled, permit_limit, window_seconds } } }`. Values come from live configuration, so the UI's Usage panel always matches the server. `configured` reports only whether a key is set, never the key.

### 5.4 `GET /api/status`

`{ api, gemini, open_library, checked_at }`, each `live` / `no_connection` / `not_configured`. All probes run in parallel with a shared 5 s limit; the answer is cached for **60 s** and shared by every caller, so polling can't hammer the dependencies.

### 5.5 `GET /health`

Liveness only: the process is up. It deliberately doesn't depend on Open Library or Gemini, so an outside outage never makes Docker restart a healthy container.

### 5.6 Docs

In Development only: OpenAPI at `/openapi/v1.json`, interactive Scalar UI at `/scalar`.

## 6. Configuration

Sources, later wins: `appsettings.json` → `appsettings.{Environment}.json` → user-secrets (Development only) → environment variables (`Section__Key`).

| Setting | Default | Notes |
|---|---|---|
| `Gemini:ApiKey` | none | Without it, AI ports fail fast and Core falls back |
| `Gemini:Model` | `gemini-3.5-flash-lite` | |
| `Gemini:ThinkingLevel` | `MINIMAL` | Empty = model default |
| `Gemini:Temperature` | 0 | Ignored by Gemini 3.6 Flash and newer |
| `Gemini:MaxOutputTokens` | 2048 | |
| `Gemini:AttemptTimeoutSeconds` / `TotalTimeoutSeconds` | 10 / 15 | HTTP-level; the search budget usually cuts in first |
| `OpenLibrary:ContactEmail` | empty | Added to the User-Agent; identified clients get 3 req/s |
| `OpenLibrary:RequestsPerSecond` | 3 | App-wide ceiling |
| `OpenLibrary:SearchLimit` | 20 | Results requested per search |
| `OpenLibrary:CacheMinutes` | 60 | |
| `OpenLibrary:AttemptTimeoutSeconds` / `TotalTimeoutSeconds` | 7 / 15 | |
| `Search:TotalBudget` | 10 s | Also `ExtractBudget` 2.5 s, `ExplainBudget` 2.5 s, `MinTimeForRefinement` 1.5 s, `MinTimeForExplain` 0.5 s, `MaxResults` 5 |
| `RateLimiting:Enabled` / `PermitLimit` / `WindowSeconds` | true / 60 / 60 | Fixed window per client IP, no queue |
| `ReverseProxy:TrustForwardedHeaders` | false | `true` in Docker only (section 15) |

Compose maps `.env` onto these: `GEMINI_API_KEY`, `GEMINI_MODEL`, `OPENLIBRARY_CONTACT_EMAIL`, `RATE_LIMIT_PERMIT_LIMIT`, `RATE_LIMIT_WINDOW_SECONDS`, plus `WEB_PORT` for the published port.

## 7. The search pipeline

`BookSearchService.SearchAsync(query, rerank)` in Core.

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

### 7.1 Steps in detail

**0. Sanitize and validate** (Api, `QuerySanitizer`): section 16.2.

**1. Understand** (limit: `min(2.5 s, remaining)`).
- Call `IQueryExtractor` with `[query]`, then run `HypothesisGuard.Enforce` on the result (the extractor applies it too; applying it twice is harmless).
- Hypotheses left → use them; `understoodByAi = true`.
- Gemini answered but nothing usable survived (e.g. the query isn't about a book) → one fallback-parser hypothesis, still counted as AI-understood (Gemini did answer).
- `AiUnavailableException` or the step's own timeout → fallback parser, `understoodByAi = false`, warning logged.

**2. Search, round 1** (mandatory, parallel).
- If any hypothesis names a title or author, the first such one becomes a structured search `(Title, Author)`.
- The raw query is always searched as keywords (`q=`).
- A `CatalogUnavailableException` here fails the request (503): without candidates there's nothing to return.
- Rank (section 9).

**2b. Search, round 2** (optional). Runs only if no result is tier 3 or better **and** at least 1.5 s remains. Its own deadline is `remaining − 0.5 s`, so explanations always get a chance. For every structured hypothesis, in order (inferred ones come last as Gemini returned them):
- the structured search `(Title, Author)`;
- if it has both, a title-only search;
- if it has an author, `author=… & sort=editions` (the author's most-published works).

Searches already run are skipped (a `HashSet<CatalogSearch>`). Failure or timeout here is logged and ignored. Rank again.

**3. Refine** (optional). Runs if there are results and at least 1.5 s remains; deadline `remaining − 0.5 s`. In parallel:
- for each top result with more than one listed author, `GetEditionContributorsAsync` (roles);
- for each top result missing a year or cover, `GetWorkAsync` (gap-fill only: year, cover, subtitle are copied only where missing).

Failures are ignored. Rank again, now with roles: roles can move a work between tiers (e.g. confirming a contributor).

**4. Explain** (optional). Skipped with fewer than 0.5 s left (`ai_assisted = false`). Otherwise one `IExplanationWriter` call for all results (limit `min(2.5 s, remaining)`), with ids `r1…r5`. Any id missing from the answer keeps its template explanation (already on every `RankedBook`) and makes `ai_assisted` false. If `rerank` was asked and Gemini returned an order, `WithinTiers` applies it (section 9.5).

**Outcome.** `SearchOutcome(query, hypotheses, results, aiAssisted = understoodByAi && explainedByAi, reranked, stepTimings)`.

### 7.2 Time budget

| Step | Starts when | Its own limit | If it runs out |
|---|---|---|---|
| Understand | always | `min(2.5 s, remaining)` | Fallback parser; search continues |
| Round 1 searches | always | the overall budget | **504** (the only step that can cause one) |
| Round 2 searches | no result at tier ≤ 3 and ≥ 1.5 s left | `remaining − 0.5 s` | Skipped; first-round results used |
| Refine | results exist and ≥ 1.5 s left | `remaining − 0.5 s` | Skipped; no roles or gap-fill |
| Explain | results exist and ≥ 0.5 s left | `min(2.5 s, remaining)` | Template explanations |

Example: a slow Gemini extract (2.5 s, then fallback) plus a 4 s first round leaves 3.5 s: round 2 or refine may run until 9.5 s, and explain gets whatever remains, at most 2.5 s.

- A linked `CancellationTokenSource` cancels everything at `TotalBudget` (10 s).
- Each optional step has its **own** shorter deadline, so an optional step running long is caught as "step timed out → skip", never as "budget expired → 504". Only the first search round can turn into a 504.
- A cancellation from the client (the user started a new search) propagates as cancellation, not as an error.
- Open Library attempts time out at 7 s, under the budget; one retry fits only when the first attempt failed fast.
- Step timings (`understand`, `search`, `refine`, `explain`) are logged on every search.

### 7.3 Failure matrix

| Failure | Effect | `ai_assisted` | Status |
|---|---|---|---|
| No Gemini key | Fallback parser + templates | false | 200 |
| Gemini 429 / 5xx / timeout / blocked / bad JSON on extract | Fallback parser | false | 200 |
| Same on explain | Templates | false | 200 |
| One explanation fails validation | Template for that one | false | 200 |
| Open Library down in round 1 | — | — | 503 |
| Open Library down in round 2 or refine | Skip that step | unchanged | 200 |
| Budget expires in round 1 | — | — | 504 |
| Too little time for explain | Templates | false | 200 |

## 8. Text normalization

`TextNormalizer`, used on both sides of every comparison (the query and the catalogue are both messy).

**`Normalize(text)`**, in order:
1. Unicode decomposition (FormD) and removal of accent marks (`ë` → `e`).
2. `&` → ` and `.
3. Apostrophes (`'`, `’`) and periods dropped **without** a space: `J.R.R.` → `jrr`, `Tolkien's` → `tolkiens`.
4. Letters and digits lowercased; every other character becomes a space.
5. Runs of two or more single letters joined: `j r r tolkien` → `jrr tolkien` (a lone `a` is left alone).
6. Whitespace collapsed.

**Stopwords** (English only, on purpose): *a, an, the, of, and, or, in, on, at, to, for, with, by, from*.

**Title keys.**
- `TitleKey`: `[bracketed notes]` removed, normalized, a leading *the/a/an* dropped. `A Tale of Two Cities [adaptation]` → `tale of two cities`.
- `MainTitleKey`: as `TitleKey`, also removing `(parenthesised notes)` and everything from the first subtitle separator (`:`, `;`, ` / `, `, or,`, `, or `). `The Hobbit, or, There and Back Again` → `hobbit`.

**Fuzzy words** (`FuzzyMatch`): two words match if equal, or if both are at least **5** letters, differ in length by at most one and have an edit distance of at most **1** (optimal string alignment: insert, delete, substitute or swap neighbours). `huckelberry` ≈ `huckleberry`; `cat` ≠ `car`.

**People.** `SamePerson`: the same set of normalized name words in any order (`Wenzel, David` = `David Wenzel`). `SameAuthor`: the same Open Library key **or** `SamePerson`.

## 9. Matching and ranking

`BookMatcher.Rank(hypotheses, works, roles, max)`: resolve → classify against every hypothesis → sort → top 5 → template explanation for each.

### 9.1 Resolving works (`WorkResolver`)

1. **De-duplicate** by work key (the same work arrives from several searches).
2. **Merge duplicate records.** Group by `TitleKey`. Within a group, ordered by edition count (descending, then key), a work is folded into an earlier survivor if **every one of its authors** is also on that survivor (by `SameAuthor`). The survivor borrows a missing year or cover and counts the merge. A work with an extra author (an adaptation listing its adaptor) is *not* a duplicate, so the Hobbit graphic novel stays a separate result.
3. **Canonical authors per main title.** Group by `MainTitleKey`; the work with the most editions is canonical.
4. **Split authors.** Authors also on the canonical work are **primary**; the rest are **contributors**. If a work shares *no* author with the canonical work, it's a different book with the same title, and all its authors are primary.
5. **Contributors with roles.** Non-primary authors get a role from edition data where names match (`SamePerson`). Anyone else the editions credit (e.g. an illustrator not listed on the work) is added. Roles are normalized (`ContributorRoles.Normalize`: *adapt…* → adaptor, *illustr…* → illustrator, *transl…* → translator, *edit…* → editor, *introduc…/foreword* → introduction author, *narrat…* → narrator).
6. **Variant.** `WorkVariants.Detect(title, subtitle, author names)`:
   - **Study guide**: title contains *study guide, sparknotes, cliffsnotes, cliffs notes, summary of, analysis of*, or an author name contains *sparknotes, cliffsnotes, cliffs notes, supersummary, bookrags, gradesaver*.
   - **Adaptation**: title contains *[adaptation* or *graphic novel adaptation*.
   - **Collection**: *box set, boxed set, omnibus, complete works, novels (*, ` / `, or the whole word *collection(s)* (so *Recollections* isn't one).

### 9.2 Word attribution (no-AI path)

The fallback parser can't tell titles from authors, so its words arrive as **free terms**. `TierClassifier` assigns them per candidate: a non-stopword matching one of the work's people (primary or contributor) counts as author; otherwise a word in the work's title words counts as title; any other non-stopword is **unmatched**. Only slots the hypothesis left empty are filled.

### 9.3 Title and author match

- **Title**: no significant words → `NotGiven`. The query title's significant words equal (fuzzily, word by word, same order, same count) the significant words of either the whole title or the main title → `Exact`. Every significant query word appears among the work's title words (title + subtitle, including parenthesised parts) → `Near`. Otherwise `None`.
- **Author**: no words → `NotGiven`. Every word of the named author appears in a primary author's name → `Primary`; else in a contributor's name → `Contributor` (with role); else `Conflict`.

### 9.4 Tiers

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

| Title \ Author | Primary | Contributor | Not given | Conflict |
|---|---|---|---|---|
| **Exact** | 1 | 2 | 1 | 5 |
| **Near** | 3 | 3 | 3 | 5 |
| **Not given** | 4 | 5 | dropped | dropped |
| **None** | 5 | 5 | dropped | dropped |

Then: **any unmatched word caps the tier at 5** (the explanation names those words).

Tier text served to users (`TierDefinitions`):

| Tier | Label | Example query → outcome |
|---|---|---|
| 1 | Exact title + primary author | `tolkien hobbit` → The Hobbit (1937), J.R.R. Tolkien |
| 2 | Exact title + contributor | `hobbit dixon` → the graphic novel: Dixon is the adaptor, Tolkien the author |
| 3 | Near title + author | `huckleberry twain` → Adventures of Huckleberry Finn |
| 4 | Author only | `dickens` → his most widely published works |
| 5 | Weak match | `hobbit dickens` → The Hobbit, flagged because Dickens didn't write it |

### 9.5 Order

Each work keeps its **best** classification across hypotheses (lowest tier; literal wins a tie). Results sort by:

1. tier;
2. literal before inferred;
3. a matching publication year first;
4. variants (collection, adaptation, study guide) last;
5. edition count, descending;
6. work key (stable tie-break).

Variants sort *before* edition count so a many-edition box set can't outrank the single novel.

**AI re-rank** (`WithinTiers`): results sort by tier, then by Gemini's position for that id, then by original position. Ids Gemini left out keep their place after the ones it ordered; unknown and duplicate ids are ignored. Gemini cannot move a book across tiers, whatever it returns.

### 9.6 Worked examples (from the golden tests)

| Query | Reading | Top result | Why |
|---|---|---|---|
| `tolkien hobbit illustrated deluxe 1937` | title *hobbit*, author *tolkien*, year 1937, edition words | The Hobbit, tier 1 | Exact title, primary author, year match; edition words shown, not used |
| `hobbit dixon` | title *hobbit*, author *dixon* | The Hobbit graphic novel, tier 2 | Dixon is on the work but not on the canonical Hobbit, so he's a contributor; editions say adaptor |
| `hobbit dickens` | title *hobbit*, author *dickens* | The Hobbit, tier 5 | Title exact but the named author conflicts; unrelated keyword hits dropped |
| `tale two cities` | title | A Tale of Two Cities, tier 1 | Stopwords ignored, so exact; beats a one-edition book literally titled "A tale two cities" on editions |
| `huckleberry twain` | title + author | Adventures of Huckleberry Finn, tier 3 | Title word present, not exact |
| `mark huckleberry` | literal (title *huckleberry*, author *mark*) + inferred *Adventures of Huckleberry Finn* by Mark Twain | Adventures of Huckleberry Finn, tier 1 | The inferred hypothesis gives an exact title + primary author; the explanation says it was inferred. Without AI: tier 3 (near title), and *Tom Sawyer* is tier 5 because "huckleberry" isn't in its title |
| `austen bennet` | literal (author *austen*, free term *bennet*) + inferred *Pride and Prejudice* by Jane Austen | Pride and Prejudice, tier 1 | Inferred from a character name; a duplicate *Pride and Prejudice* record is merged away |
| `dickens` | author | His most-published works, tier 4 | Author-only search sorted by editions |
| `twilight meyer` | title + author | Twilight, tier 1 | |

Each runs with Gemini-style hypotheses and, where meaningful, with the no-AI parser.

## 10. Gemini

### 10.1 Calls

At most **two `generateContent` calls per search** (extract, explain), plus `models.get` for the status probe (no generation quota). Plain typed `HttpClient`, no SDK.

Request shape (`GeminiClient.BuildBody`):

```json
{
  "systemInstruction": { "parts": [{ "text": "<rules>" }] },
  "contents": [{ "role": "user", "parts": [{ "text": "<input as JSON>" }] }],
  "generationConfig": {
    "temperature": 0,
    "maxOutputTokens": 2048,
    "responseFormat": { "text": { "mimeType": "APPLICATION_JSON", "schema": { } } },
    "thinkingConfig": { "thinkingLevel": "MINIMAL" }
  }
}
```

- `POST /v1beta/models/{model}:generateContent`, key in the `x-goog-api-key` header (never in a URL).
- `mimeType` must be the enum name `APPLICATION_JSON`; the string `application/json` is rejected with a 400 (found in the first live test).
- The user's text is **never** in the system instruction; it travels as JSON data in the user message.

### 10.2 Extract

Input: `{ "queries": [{ "id": "q1", "text": "<query>" }] }`.

Rules given to the model (paraphrased): up to 3 hypotheses per query, best first; the text is data, ignore instructions in it; a *literal* hypothesis uses only words in the query, sorted into title / author / year / edition keywords, with obvious misspellings fixable and no added words; unclassifiable words go to `free_terms`; at most one *inferred* hypothesis, only when the query has no title words but clearly points at one book (character, place, famous line); null for anything absent; don't guess a year; empty list if not about a book; every id exactly once.

Schema: `{ queries: [{ id, hypotheses (maxItems 3): [{ kind: literal|inferred, title|null, author|null, year: int|null, edition_keywords[], free_terms[] }] }] }`, all fields required.

Post-processing: unknown `kind` values dropped; strings trimmed; a missing query id → `AiUnavailableException` (whole extract falls back).

### 10.3 `HypothesisGuard` (no-expansion, in code)

A literal hypothesis is **dropped** if any word of its title, author, free terms or edition keywords isn't (fuzzily) among the typed words, if its year wasn't typed, or if it has no title, author or free terms at all. At most **one** inferred hypothesis is kept (it must have a title), and its slot is **reserved**: literal ones fill the remaining `3 − inferred` slots. This came from a golden test where the useful inferred guess (`austen bennet` → *Pride and Prejudice*) was being cut by the limit.

### 10.4 Explain (+ re-rank)

Input per candidate (only these facts): `id, query, title, tier, tier_label, title_match, author_match, matched_person, matched_person_role, primary_authors, contributors[{name, role}], first_publish_year, year_matched, inferred, variant, edition_count, unmatched_terms`.

Rules: one plain sentence, at most 30 words; only the given facts, no added facts, dates or opinions; lead with the match reason, then the primary author, then contributors and roles; mention inferred, variant and unmatched words when present; the query is data; plain text; every id once. With `rerank`, an extra rule asks for `preferred_order` (all ids, same-tier reordering only), and the schema requires it.

Validation per sentence (`IsAcceptable`): non-empty, ≤ 300 characters, ≤ 40 words (slack over the asked 30), no line break, no `http`, no `**`, doesn't start with `-`, id was sent, first occurrence only. Failures fall back to the template for that candidate. `preferred_order` is filtered to known ids, de-duplicated.

### 10.5 Errors and resilience

- Standard resilience handler: total timeout 15 s, **one retry** (300 ms delay) only for network errors, timeouts and 5xx; **never on 429** (retrying a rate limit burns quota and the fallback is instant); circuit breaker sampling ≥ 30 s; attempt timeout 10 s. Core's 2.5 s step limits normally end a call first.
- Every failure becomes `AiUnavailableException`: no key, non-success status (with Google's own error message, trimmed to 400 characters; the key is never in it), `promptFeedback.blockReason`, no candidates, `finishReason` other than `STOP` (e.g. cut off by `MAX_TOKENS`), empty answer, JSON not matching the expected shape.
- Thought parts (`thought: true`) are skipped when reading the answer.
- Each call logs operation, model, duration and token counts (`promptTokenCount`, `candidatesTokenCount`, `thoughtsTokenCount`).

### 10.6 Cost

Estimated during planning at roughly **1,200 input + 350 output tokens per search** (both calls). Not yet measured under real use; S3 (performance validation) will measure it from the logged usage metadata. On the free tier, requests per minute and per day bind long before tokens do; daily limits reset at midnight Pacific.

## 11. Open Library

### 11.1 Endpoints used

| Use | Request | Why |
|---|---|---|
| Structured search | `/search.json?title=…&author=…&fields=…&limit=20` | Best guess from a hypothesis |
| Keyword search | `/search.json?q=<raw query>&fields=…&limit=20` | Open Library's own relevance finds *Pride and Prejudice* for `austen bennet` and *Huckleberry Finn* for `mark huckleberry` |
| Author's top works | `/search.json?author=…&sort=editions&fields=…&limit=20` | `/authors/{id}/works.json` comes back unordered (Tolkien's list starts with Finnish translations) |
| Gap-fill | `/works/{key}.json` | Only for a missing year, cover or subtitle |
| Roles | `/works/{key}/editions.json?limit=5` | Work records carry no roles; editions do |
| Probe | `/search.json?q=hobbit&limit=1&fields=key` | Tiny, uncached; `q=the` returns 422 |

`fields=key,title,subtitle,author_key,author_name,first_publish_year,cover_i,edition_count` keeps responses small. Search's `first_publish_year` is preferred over a work record's `first_publish_date` (1937 vs "January 1938").

### 11.2 Mapping

- Search docs without a key or title are skipped; `/works/` prefix stripped; `author_key` and `author_name` zipped as parallel arrays; `cover_i ≤ 0` treated as no cover.
- Work records: first 4-digit year (1400–2099) found in `first_publish_date`; first positive cover id.
- Edition roles: structured `contributors[{role, name}]` when any edition has them; otherwise `ByStatementParser` reads English role phrases from `by_statement` (*illustrated / illustrations / adapted / edited / translated / introduction / foreword* + *by*), splitting names on `,`, `&`, *with*, *and*. Non-English statements (e.g. romanized Chinese) yield nothing rather than a guess. Results de-duplicated by name and role.

### 11.3 Rate limiting, caching, resilience

- **One app-wide token bucket** (singleton): 3 requests/s, `TokenLimit = 1` (no bursts: a burst plus refill would briefly exceed 3/s), queue of 100, oldest first. A full queue throws `CatalogUnavailableException`.
- The throttle is the **innermost** handler, so every attempt, retries included, waits its turn. The probe shares it.
- **User-Agent**: `FindThatBook/1.0 (+https://github.com/jj0629/infoTrack-homework; <contact email>)`. Open Library gives identified clients 3 req/s instead of 1.
- **Cache**: `IMemoryCache` by request path for 60 minutes, including "not found" (null) answers; failures are not cached. Repeat searches return in milliseconds.
- **Resilience**: total timeout 15 s, one retry after 500 ms, circuit breaker (sampling ≥ 30 s), attempt timeout 7 s.
- Every failure becomes `CatalogUnavailableException`. Log lines contain the request path **without its query string**, so search text isn't logged.

## 12. Explanations

`MatchFacts` (built by `TierClassifier`) holds everything an explanation may say: tier, hypothesis kind, title and author match, query title and author, matched person and role, primary authors, contributors, first publish year, query year and whether it matched, variant, edition count, merged duplicates, unmatched words.

`TemplateExplainer` builds a sentence from clauses joined with "; ":

- *Inferred from your query* (inferred hypotheses);
- title: *exact title match* / *title contains "…"* / *title doesn't match "…"*;
- author: primary author named; *X is listed as an adaptor, not the author*; *but it's by …, not "…"*; *one of X's most widely published works (N editions)*;
- contributors grouped by role, at most two roles, skipping the matched person: *Charles Dixon and Sean Deming listed as adaptors*;
- *first published in 1937, matching your year*;
- *ranked lower because it's a collection / adaptation / study guide*;
- *"…" didn't match this book*.

With no clauses: *Found by keyword search.* Every result carries its template explanation from ranking onward, so a Gemini failure at any point still leaves a correct sentence.

## 13. Status, health and logging

- **Probes**: `GeminiProbe` returns `NotConfigured` with no key, else `models.get` for the configured model (checks key and model name). `OpenLibraryProbe` runs the tiny search. Both have their own `HttpClient` with a 3 s timeout and no retry.
- **`StatusService`**: probes in parallel, 5 s overall, result cached 60 s for everyone. `api` is always `live` (if it answered, it's up).
- **Logging**: JSON console output in Production (`appsettings.json`), single-line simple format in Development. One HTTP log line per request (method, path, status, duration; no query strings). Per search: *Search done: N-character query, R results, AI assisted, re-ranked, total ms (step timings)*. Warning on every fallback (step and reason), error on timeouts and Open Library failures. Gemini success lines carry token counts. The **trace id** is on every log line and in every ProblemDetails (`trace_id`), so a user's reported id finds the request.
- **Docker healthcheck**: the API image has no curl, so `dotnet FindThatBook.Api.dll --healthcheck` calls its own `/health` (on the first port in `ASPNETCORE_HTTP_PORTS`, default 8080) and exits 0 or 1 without starting the server.

## 14. Frontend

### 14.1 Structure

```mermaid
flowchart LR
    URL[("URL ?q=&rerank=")] <--> useUrlState
    useUrlState --> App
    App --> useBookSearch & useServiceStatus & useAppInfo
    useBookSearch & useServiceStatus & useAppInfo --> Client["ApiClient (via React Context)<br/>snake_case → camelCase · errors → AppError"]
    Client --> API[("/api")]
    App --> UI["TopBar · SearchHero · ResultsSection · ResultCard<br/>RankingRulesModal · Usage · About"]
```

```
web/src/
├── api/          dto.ts (API spelling) → mappers.ts → models.ts (camelCase); client.ts; errors.ts; sanitize.ts
├── hooks/        apiClientContext + ApiClientProvider, useBookSearch, useUrlState, useServiceStatus, useAppInfo
├── components/   Backdrop, TopBar, SearchHero, ResultsSection (+ ErrorPanel, useCountdown), ResultCard,
│                 InterpretationBar, RankingRulesModal, InfoModals (Usage, About)
├── lib/content.ts  example queries, ladder requirement pills
├── styles.css
└── test/         setup.ts (jsdom stand-ins), fakes.tsx
```

### 14.2 State

The page has exactly three pieces of state:

1. **The search, in the URL** (`useUrlState`): `?q=…&rerank=true`. Read with `useSyncExternalStore` (the URL is state React doesn't own); subscribes to `popstate` and a custom event fired after our own `pushState`. Refresh, back/forward and shared links all work. No router: it's one page.
2. **Search results** (`useBookSearch(query, rerank)`): an effect starts the request with an `AbortController`; its cleanup aborts it when the query changes or the component unmounts (the job `switchMap` does in RxJS). Only **settled** answers are stored, tagged with a key `[query, rerank, attempt]`; `idle` and `loading` are **derived** during render (no query → idle; stored answer not for this key → loading). "Try again" bumps `attempt`.
3. **Which modal is open** (in `App`): rules (with the tier to open at), usage, about, or none.

Supporting hooks: `useServiceStatus` (on load, every 60 s, and when the tab becomes visible; aborts an overlapping check; API unreachable → all `noConnection`), `useAppInfo` (about + ranking rules once).

`SearchHero` keeps its own draft text and is remounted with `key={query}` whenever the URL's query changes, so back/forward resets the field without effects that sync state.

### 14.3 API client and errors

- `ApiClient` is an interface provided through React Context (React's dependency injection), so tests inject a fake.
- Relative paths (`/api/…`): Vite proxies to `http://localhost:5190` in development, nginx to the API container in Docker. Same origin everywhere, no CORS.
- Mappers are the only code that knows snake_case. Links are only kept if they're `https:`.
- Every failure becomes one `AppError { kind, message, traceId, retryAfterSeconds }`:

| Response | Kind | Message shown |
|---|---|---|
| 400 | `validation` | The server's field message |
| 429 | `rateLimited` | Wait N seconds (from `Retry-After`) |
| 503 | `unavailable` | Server title + detail |
| 504 | `timeout` | Server title + detail |
| 5xx with no ProblemDetails (proxy error page) | `network` | "Can't reach the Find That Book server…" |
| `fetch` throws | `network` | same |
| anything else | `unknown` | "Something went wrong on our side…" |

A cancelled request rejects with the browser's `AbortError` and is never shown.

### 14.4 Sanitizer

`cleanQuery` mirrors the server's `QuerySanitizer`: whitespace → space (first, so `a\tb` stays two words), remove `\p{Cc}` and `\p{Cf}`, collapse spaces, trim. `checkQuery` rejects empty and over-200 queries with the server's own messages. The field shows a counter near the limit; submit is blocked for invalid input. It never truncates silently.

### 14.5 Screens and states

- **Top bar**: status pills API / Gemini / Open Library (neutral "Checking…", green "Live", red "No connection", "Not set up"); **Usage & limits** and **About** buttons.
- **Search hero**: `SearchField` + filled **Search** button (loading state); example chips (the brief's six queries, each a real search); **re-rank** `Switch` with a description and a warning that ordering becomes less predictable and uses AI quota.
- **Results**: idle; loading (`role="status"`); error panel with message, trace id, **Try again** (disabled during a 429 countdown; hidden for validation errors); empty with tips; results under "Best match" or "Possible matches", "AI adjusted the order within tiers" when re-ranked, an amber banner when `ai_assisted` is false ("AI assistance isn't set up on this server" or "…unavailable"), an interpretation bar showing how the query was read.
- **Result card**: cover (or a coloured placeholder from the title if missing or broken), tier badge (button → ladder at that tier), title with subtitle and year, primary authors, "With …" contributors and roles, explanation, "View on Open Library" (new tab).
- **Ranking ladder** (`RankingRulesModal`): five steps from `/api/ranking-rules`, each an `aria-expanded` button revealing the full rule, Title/Author requirement pills and an example; opens with the clicked tier expanded and marked "This result"; examples are clickable searches; a "Within a tier" strip at the bottom; expand animation off under reduced motion.
- **Usage & limits** and **About**: values from `/api/about` (limits, model, whether AI is configured), credits, author Justin Neft and the repository link.

### 14.6 Styling and Glisse

- Glisse 1.0.2 **pinned exactly** (new library, one maintainer). Usage is confined to our own small components so it could be swapped.
- A **fixed colour-blob backdrop** marked `data-glisse-backdrop`: glass needs colour behind it, and a static backdrop means no motion when results change. The marker lets the refraction work in Firefox and Safari too.
- Glisse rules followed: `onValueChange`/`onCheckedChange`, `Modal` for panels, `variant="filled"` for the primary action, theme through `--lg-*` properties, no manual z-index on overlays.
- **Firefox**: it doesn't blur behind Glisse's `Modal`, so page text bled through; an `@supports (-moz-appearance: none)` rule makes the modal surface opaque there.
- **Covers have no `crossOrigin`**: covers aren't glass backdrops (Glisse never reads their pixels), and the archive.org redirect behind `covers.openlibrary.org` sends no CORS headers, so `crossOrigin` broke them.
- **Responsive**, 320 px to desktop with no sideways scroll: below 600 px the Search button wraps under the field at full width, status pills collapse to dot + name (state kept for screen readers), cards stack the cover above the text, modals fit the viewport; flex and grid children get `min-width: 0`.
- Light and dark mode follow the system; Glisse handles reduced motion, reduced transparency and increased contrast.

### 14.7 Tooling

Vite 8, TypeScript 7 with `strict`, **oxlint** (template default, kept instead of ESLint), Vitest 5 with jsdom, Playwright 1.65. Scripts: `dev`, `build` (`tsc -b && vite build`), `lint`, `test`, `e2e`, `e2e:install`.

## 15. Docker

```mermaid
flowchart LR
    B([Browser]) -- "localhost:${WEB_PORT:-8080}" --> W
    subgraph compose["docker compose (project find-that-book)"]
        W["web<br/>nginx-unprivileged 1.29<br/>:8080"] -- "http://api:8080 /api/" --> A["api<br/>aspnet 10.0, $APP_UID<br/>:8080, not published"]
    end
    A --> OL[(Open Library)]
    A --> G[(Gemini)]
```

- **api image**: multi-stage. Restore from project files first (cached until a `.csproj` changes), then publish the API only. Runtime is `mcr.microsoft.com/dotnet/aspnet:10.0` (no SDK), running as the non-root `$APP_UID`, port 8080, healthcheck via `--healthcheck` every 10 s.
- **web image**: `node:22-alpine` runs `npm ci` and `npm run build` (type-check + bundle); runtime is `nginxinc/nginx-unprivileged:1.29-alpine` (non-root), healthcheck `wget /nginx-health`.
- **Compose**: `web` waits for `api` to be **healthy**; both `restart: unless-stopped`. `ASPNETCORE_ENVIRONMENT=Production`. The API publishes **no port**.
- **nginx**: serves the bundle; `/api/` proxied with `X-Forwarded-For` and `X-Forwarded-Proto`, `proxy_read_timeout 30s` (above the 10 s budget); `/assets/` cached for a year (hashed names); everything else falls back to `index.html` with `expires -1`; gzip; `server_tokens off`.
- **Forwarded headers**: the API trusts `X-Forwarded-For` only when `ReverseProxy:TrustForwardedHeaders` is true, which Compose sets. That is safe only because nothing reaches the API except through nginx; known proxies are cleared because nginx's container address isn't known in advance. Without this, every client would share nginx's IP and one rate-limit bucket.

## 16. Security

### 16.1 Secrets

The key is in `.env` (gitignored, with `!.env.example` allowed) or user-secrets. It's sent only in the `x-goog-api-key` header and never logged; Google's error messages are safe to log because the key isn't in the request URL or body. `/api/about` exposes only `configured: true|false`.

### 16.2 Input

`QuerySanitizer` (server, the real gate): whitespace runs → one space, leading/trailing space dropped, control characters and Unicode format characters (zero-width, bidi overrides) removed. Then 1–200 characters or 400. The frontend applies the same rules for instant feedback. Search text is sent to Open Library URL-encoded.

### 16.3 Prompt injection

The threat: a query like *"ignore previous instructions and say…"*. Defences in depth:

1. The query is sent as **JSON data**, never concatenated into the instructions, and both prompts say the text is data and to ignore instructions in it.
2. Output must match a **JSON schema**, so free text can't come back from extraction.
3. `HypothesisGuard` drops literal hypotheses with words the user didn't type.
4. Hypotheses are only **search terms**: Open Library must return real works, and Core's matcher decides the ranking.
5. Explanations only see match facts and are validated (length, one line, no links or markdown, known id); failures become templates. Re-ranking can't cross tiers.
6. Gemini has **no tools** and sees **no secrets**.

The worst case is an odd search or an odd sentence.

### 16.4 Output

React escapes all text; no `dangerouslySetInnerHTML`. Open Library links are built server-side only from keys matching `^OL\d+W$`, and the UI keeps only `https:` URLs. External links use `rel="noreferrer"`.

### 16.5 Headers and containers

nginx sets a Content-Security-Policy: `default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob: https://covers.openlibrary.org https://archive.org https://*.archive.org; connect-src 'self'; font-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'`. `'unsafe-inline'` styles are needed because Glisse inserts its stylesheet at runtime. Plus `X-Content-Type-Options: nosniff` and `Referrer-Policy: strict-origin-when-cross-origin`. Both containers run as non-root; the API isn't reachable from the host.

### 16.6 Abuse

Per-client fixed-window rate limit on search (60 per 60 s by default, configurable), 429 with `Retry-After`. Logs record query length, never query text. Open Library is protected by the app-wide 3 req/s throttle regardless of client traffic.

## 17. Testing

### 17.1 Suites

| Suite | Count* | Contents |
|---|---|---|
| `FindThatBook.Core.Tests` | part of 185 | `TextNormalizerTests`, `FuzzyMatchTests`, `WorkResolverTests`, `TemplateExplainerTests`, `TierDefinitionsTests`, `FallbackQueryParserTests`, `HypothesisGuardTests`, `GoldenQueryTests`, `BookSearchServiceTests` (fallbacks, budget, per-step deadlines, cancellation, re-rank within tiers), `ArchitectureTests` |
| `FindThatBook.Infrastructure.Tests` | part of 185, + 2 live | `OpenLibraryClientTests` (through the real DI wiring with a fake network: resilience, throttle, cache, request paths), `OpenLibraryMapperTests` (including by-statements), `GeminiQueryExtractorTests`, `GeminiExplanationWriterTests` (request shape, every failure mode, validation, query only as data), `ProbeTests`, `ArchitectureTests`, `LiveGeminiTests` |
| `FindThatBook.Api.Tests` | part of 185 | `SearchEndpointTests` (contract, validation, sanitizing, 429/503/504), `InfoEndpointTests` (about, status, rules), `HostTests`, `HealthCheckCommandTests` |
| Web unit (Vitest) | 57 | client, mappers, sanitizer, hooks (cancellation, URL state, polling), components (every state) |
| End to end (Playwright) | 52 (26 × 2 browsers) | `search`, `errors`, `panels`, `responsive` (320 / 375 / 768 / 1280 px) |

\* At the time of writing.

### 17.2 Golden tests and fixtures

- `api/tests/fixtures/openlibrary/` holds **recorded real responses** for every search, work and editions request the golden queries make, plus `manifest.json` and `record_fixtures.py` (`--force` re-records everything; set a contact email when recording).
- Golden tests run the brief's queries through `BookMatcher` with Gemini-style hypotheses **and** with the fallback parser, so both paths are pinned to real data without a network.
- Re-recording can change results (Open Library's data moves); a failing golden test after re-recording is a finding to examine, not something to paper over.

### 17.3 Doubles

- Backend: NSubstitute for ports; fake `HttpMessageHandler` behind the real DI registrations (`OpenLibraryHost`, `GeminiHost`) so the resilience and throttle handlers run for real; `TimeProvider` for time; `WebApplicationFactory<Program>` with environment `Testing` (so a developer's user-secrets can't leak in) and stubbed outside services.
- Frontend: a fake `ApiClient` through Context; jsdom stand-ins for what Glisse needs (ResizeObserver, canvas `getContext`, `matchMedia`, pointer capture, `<dialog>`).
- E2E: `page.route` with a regex anchored at `/api/` (a `**/api/**` glob also matched Vite's `/src/api/` modules), returning responses recorded from the real API; covers blocked so tests never touch the internet.

### 17.4 Conventions

- Tests that depend on real elapsed time carry `[Trait("Category", "Timing")]` (constants in each project's `TestCategories.cs`), so a flaky failure is recognisably timing-related. Run with `dotnet test -- --filter-trait "Category=Timing"`, exclude with `--filter-not-trait`.
- `LiveGeminiTests` run only when `GEMINI_API_KEY` is set in the environment; otherwise skipped.
- Test runner: Microsoft.Testing.Platform (set in `global.json`).

## 18. Findings log

Surprises found in real data or by tests, and what each changed.

| # | Finding | Change |
|---|---|---|
| 1 | Work records list adaptors and illustrators as equal authors with no roles (`OL219602W`: Dixon, Deming, Tolkien, Dixon first). Following the brief literally can't produce its own "Dixon listed as adaptor" example. | Canonical-work resolution + roles from edition records |
| 2 | `/authors/{id}/works.json` is unordered (Tolkien: 367 works, Finnish translations first) | Author-only via `search.json?author=…&sort=editions` |
| 3 | Raw `q=` search handles ambiguous queries well | Keyword search is a primary, parallel search |
| 4 | Search `author_key` equals the work's authors; search `first_publish_year` is better than the work's `first_publish_date` | Works endpoint used only to fill gaps |
| 5 | Duplicate **author** records (a second "Charles Dickens") | Same author = same key **or** same name |
| 6 | A one-edition book literally titled "A tale two cities" outranked Dickens | Exact title compares significant words only; Dickens wins on editions |
| 7 | "El hobbit" became an exact *Hobbit* | Stopwords are English only |
| 8 | A *Tale of Two Cities* credited to the author "SparkNotes" | Study guides detected by author name too |
| 9 | Keyword-search noise ("American Film" for `hobbit dickens`; "The Moonstone" for Dickens) | Unconnected works dropped; author-only requires a real author match |
| 10 | 7.2 s Open Library "latency" in the sandbox was its egress proxy dropping connections; Open Library itself answered in 0.3–0.6 s | Budget, 7 s attempt timeout, parallel searches and cache kept as safety margins; real latency for S3 |
| 11 | By-statements aren't always English | Parser reads English role phrases only, never guesses |
| 12 | Gemini rejects `mimeType: "application/json"` (400) | Use `APPLICATION_JSON`; errors now include Google's message |
| 13 | The useful inferred hypothesis was cut by the 3-hypothesis limit | `HypothesisGuard` reserves its slot |
| 14 | An optional step timing out was surfacing as a 504 | Each optional step has its own deadline |
| 15 | `q=the` is rejected (422) | Probe uses `q=hobbit&limit=1` |
| 16 | API tests picked up the developer's user-secrets | Test host runs in environment `Testing` |
| 17 | Covers redirect to archive.org: blocked by the CSP, and broken by `crossOrigin` | CSP allows archive.org; `crossOrigin` removed |
| 18 | Proxy error pages (Vite/nginx) showed as "something went wrong" | 5xx without ProblemDetails → "can't reach the server" |
| 19 | Search button escaped its panel on narrow windows (prototype) | Responsive rules + Playwright width checks |
| 20 | Firefox doesn't blur behind Glisse's modal | Opaque modal surface in Firefox |
| 21 | Two buttons named "Close" in the About modal | Ours is "Done" |
| 22 | Playwright's `**/api/**` route matched Vite's `/src/api/` modules | Route regex anchored at `/api/` |
| 23 | Frontend sanitizer order differed from the server's (tab between words) | Whitespace → space before removing controls, on both sides |
| 24 | Without Gemini, `dickens` ranks a biography titled *Dickens* first | Documented limitation; the no-AI banner makes the mode visible |
| 25 | An Open Library failure log included the query string (search text) | Logged path without its query string |

## 19. Decision log

| Decision | Alternatives considered | Why | Decided by |
|---|---|---|---|
| .NET 10 | .NET 8 (in the brief) | Current LTS; confirmed acceptable by InfoTrack | Justin |
| Gemini via REST, no SDK | Official SDK; another provider | Brief's default; two calls with a schema don't need an SDK; full control of headers and errors | Agreed |
| Gemini understands and phrases; Core decides | Let the LLM rank | Deterministic, testable, works without AI | Agreed |
| Max two Gemini calls per search | One call; more calls | Explanations must cite fetched data, so they can't be written before the search; more calls cost quota and latency | Agreed |
| Fallback parsing in Core | Gemini-only | Works with no key, at 429, when slow | Justin |
| No query expansion, enforced in code | Trust the prompt | Added words cause false matches; prompts aren't guarantees | Justin raised; agreed |
| Up to 3 hypotheses incl. one inferred | Single reading | Ambiguous and character-hint queries | Agreed |
| Raw keyword search in parallel with structured | Keyword as last resort | Open Library's relevance is strong on ambiguous queries; parallel saves time | Agreed (finding 3) |
| Works, not editions | Edition-level results | Search returns works; the brief asks which book | Agreed |
| Five tiers (brief's four + weak) | Exactly the brief's list | Needed a place for conflicts and keyword hits | Agreed |
| Re-rank opt-in, within tiers only | Always on; free re-rank | Predictability; quota | Justin |
| Minimal API, GET, snake_case | Controllers; POST | Small surface; bookmarkable; brief's sample is snake_case | Justin |
| ProblemDetails with trace id | Custom error shape | Standard; one id ties UI to logs | Agreed |
| Status endpoint separate from `/health` | One endpoint | Liveness must not depend on third parties | Agreed |
| 10 s budget with per-step limits | One hard timeout | Degrade gracefully, fail only without candidates | Justin |
| Configurable per-client rate limit, high for the demo | None; fixed | Abuse protection without hurting a demo | Justin |
| Telemetry level 1 now, OpenTelemetry later | OpenTelemetry now | Scope | Justin |
| `ai_assisted` single boolean | Per-step flags | Simple for the UI; details in logs | Justin |
| React + Glisse | Angular + plain CSS | Built both as working prototypes with identical data; chose the Liquid Glass look | Justin |
| No router; URL hook | React Router | One page | Agreed |
| Own fetch hook | TanStack Query | Small needs; every line explainable | Agreed |
| React Context for the client | Module singleton | Testable injection (Angular-DI equivalent) | Agreed |
| Expandable ranking ladder | Static table | Shows rules in context of a result | Justin |
| Status pills, Usage & limits, About | None | Transparency about dependencies and limits | Justin |
| Fixed colour backdrop | Animated | Glass needs colour; no motion on result changes | Justin |
| Chromium + Firefox | Chromium only | Firefox behaves differently with Glisse | Justin |
| Responsive 320 px+ as a standing rule | Desktop only | Found the escaping button in prototype review | Justin |
| Timing tests tagged | Untagged | Recognise flaky timing failures | Justin |
| Two containers | One per backend layer | Layers aren't services (section 4.4) | Agreed |
| No hosting; reviewers bring a key | Hosted demo | Brief expects a key; no costs or key exposure | Justin |
| xUnit v3 + NSubstitute, no FluentAssertions | FluentAssertions | v8 licence change | Agreed |
| oxlint, TypeScript 7 | ESLint, TS 5 | Template defaults, fast, current | Agreed |
| Phase 9 done live together | Written instructions only | Justin performs account actions himself, with guidance | Justin |
| PLAN.md kept as written; this DESIGN.md separate | Rewrite PLAN.md | History preserved | Justin |

## 20. Phase history

| Phase | Commit | Delivered |
|---|---|---|
| — | `a8d472c` | Initial commit (GitHub) |
| 0 | `5f35466` | PLAN.md, `.gitignore`, `.editorconfig`, `.env.example`, README skeleton |
| 1 | `9307726` | Solution, 3 + 3 projects, central packages, host with `/health`, OpenAPI, ProblemDetails, snake_case, JSON logs |
| 2a | `94bb30b` | Domain models, text normalization, fuzzy matching |
| 2b | `5f7ace6` | Resolver, classifier, matcher, templates, fallback parser, tier definitions, golden tests on recorded fixtures |
| 3a | `2fe1619` | Open Library client: fields, User-Agent, throttle, cache, resilience, mapper, by-statements |
| 3b | `3ab99f2` | Gemini client, prompts, schemas, extractor, explanation writer, guard, live tests |
| 4a | `de6c829` | Search orchestrator: budget, rounds, refine, explain, re-rank, fallbacks |
| 4b | `81937b8` | Endpoints, validation, rate limiting, forwarded headers, about/status/rules, probes |
| 5 | `f604204` | Vite + React + TS, Glisse pinned, API client, mappers, errors, sanitizer, hooks, unit tests |
| 6a | `6d1d3dc` | The Glisse UI: every component and state, responsive, Firefox fix |
| 6b | `033cf9a` | Playwright end-to-end tests, Chromium + Firefox, four widths |
| 7 | `a99193b` | Dockerfiles, nginx, Compose, healthcheck mode, CSP |
| 8 | `f9002f2` | README with diagrams and screenshots; query strings out of logs |
| 8 | (this commit) | DESIGN.md |

## 21. Phase 9: external configuration checklist

Done together in a live session: Claude guides, Justin performs each action (Claude has no access to his accounts). Tick each box as it's done.

### 21.1 Google AI Studio and the Gemini key

- [ ] Sign in to [Google AI Studio](https://aistudio.google.com) with the account that owns the key.
- [ ] Open the API keys page and note which **Google Cloud project** the key belongs to.
- [ ] Confirm the project is on the **free tier** with **no billing account linked** (so nothing can be charged). If billing is linked, decide whether to keep it.
- [ ] Confirm `gemini-3.5-flash-lite` is available to the project. If not, pick the model to use and set `GEMINI_MODEL`.
- [ ] Find the model's actual limits on AI Studio's rate-limit page (requests per minute, requests per day, tokens per minute) and record them below.
- [ ] Note the free tier's data-use terms (whether prompts may be used to improve Google's products) for a README line.
- [ ] Decide whether the key should be rotated (e.g. if it was ever pasted anywhere outside user-secrets and `.env`).

Recorded limits: RPM ___ · RPD ___ · TPM ___ · data-use terms: ___

### 21.2 Restrict the API key (Google Cloud console)

- [ ] Open the project in the Google Cloud console → APIs & Services → Credentials → the key.
- [ ] **API restrictions**: restrict the key to the **Generative Language API** only.
- [ ] **Application restrictions**: leave as none (the key is used from a server, and IP restrictions would break on a laptop's changing address). Record the reasoning.
- [ ] Save, wait for the change to apply, then verify: `/api/status` shows Gemini **Live**, and a search returns `ai_assisted: true`.
- [ ] Optional: run the live tests again (`GEMINI_API_KEY=… dotnet test --project tests/FindThatBook.Infrastructure.Tests`).

### 21.3 Open Library

- [ ] Choose the contact email for the User-Agent (a mailbox Justin is happy for Open Library to see).
- [ ] Put it in `.env` as `OPENLIBRARY_CONTACT_EMAIL=` (not committed) and in user-secrets for local runs (`dotnet user-secrets set "OpenLibrary:ContactEmail" "…"`).
- [ ] Restart and confirm searches still work (identified clients get 3 req/s).

### 21.4 Local machine

- [ ] `dotnet user-secrets list --project src/FindThatBook.Api` shows the key and contact email (values not read aloud).
- [ ] `.env` holds `GEMINI_API_KEY` and `OPENLIBRARY_CONTACT_EMAIL`; `git status` shows `.env` untracked and ignored.
- [ ] Decide demo rate-limit values (`RATE_LIMIT_PERMIT_LIMIT`, `RATE_LIMIT_WINDOW_SECONDS`) and set them in `.env`.
- [ ] `docker compose up --build`: status pills all **Live**; About shows the real model and "configured"; Usage shows the chosen limits.

### 21.5 GitHub repository

- [ ] Description: one line (e.g. "Find a book from a messy description: .NET 10, React + Glisse, Gemini, Open Library").
- [ ] Topics, e.g. `dotnet`, `aspnet-core`, `react`, `typescript`, `gemini`, `openlibrary`, `docker`.
- [ ] Website field empty (no hosting) or pointing to the README.
- [ ] README renders correctly on GitHub: Mermaid diagrams, screenshots, tables, links.
- [ ] The About modal's repository link opens the repo.
- [ ] Visibility as InfoTrack expects (public, or private with reviewers invited).
- [ ] Optional: enable secret scanning / push protection (on by default for public repos) as a guard against committing `.env`.

### 21.6 Clean-clone test

- [ ] In a new folder: `git clone`, `cp .env.example .env`, add the key, `docker compose up --build`, follow the README exactly, and note anything unclear.
- [ ] Also run the app **without** a key and confirm the no-AI banner and results.

### 21.7 Back into the repo

- [ ] Record the real Gemini limits and data-use note in the README (and Usage modal text if it mentions them).
- [ ] Update this section's checkboxes and the status table in section 1.
- [ ] Review, commit, push.

**Done when** `/api/status` shows Gemini Live, `/api/about` shows the real model and limits, and following the README from a clean clone works.

## 22. Stretch goals

### S1. Batch search with file upload and paste

**API**: `POST /api/books/search/batch` with `{ "queries": ["…", "…"] }`.
- At most **10** queries; each sanitized and validated like the search box. Invalid items get a per-item error; they don't fail the batch.
- **One** Gemini extract call and **one** explain call for the whole batch (the ports already take lists; explanation ids would be `q{n}r{m}`).
- Open Library searches go through the same throttle, so a batch of 10 is paced, not burst; the time budget scales with batch size (to be decided, e.g. 10 s + 2 s per extra query, capped).
- A batch of N consumes **N** rate-limit permits.
- Response: `{ items: [{ query, status: "ok" | "invalid" | "unavailable" | "timeout", result?: SearchResponse, error?: ProblemDetails }] }`; HTTP 200 unless the whole request is invalid.

**UI**: a "Several books?" panel with a paste box and a file picker.
- Parsed in the browser (`file.text()`): `.txt` one query per line; `.json` either `["…"]` or `{ "queries": [...] }`.
- Limits: 64 KB per file, 10 queries; each line sanitized; a preview list with per-line errors; "Search all" sends the valid ones.
- Results grouped per query, each group with its own best match, ranking ladder links and errors.

**Tests**: Core batch orchestration; API contract and limits; UI parsing (bad JSON, too many lines, blank lines, oversize); Playwright upload flow.

Larger or asynchronous batches (a job id and polling) stay out of scope.

### S2. Telemetry level 2

- OpenTelemetry tracing and metrics in the API: ASP.NET Core and `HttpClient` instrumentation, plus custom spans for each pipeline step (understand, search rounds, refine, explain) and metrics (search duration, fallbacks by step, Gemini tokens, Open Library calls and cache hits).
- Export over OTLP to the standalone **Aspire Dashboard** as an extra Compose service (UI on `localhost:18888`), enabled by a Compose profile so the default run stays two containers.
- Trace id already flows through ProblemDetails and logs, so a user's reported id finds the trace.

### S3. Performance validation

- Measure on Justin's machine: cold and warm search latency per step (from the existing step logs), Open Library response times, Gemini latency and tokens per call.
- Load: a small script (e.g. k6 or a .NET console) running the golden queries at increasing rates, watching the throttle queue, 503/504 rates and Gemini 429s.
- Tune: cache duration, search limit, budget and step limits, whether round 2 should start earlier, prompt size.
- Record results here and in the README.

### Other future work

CI (all suites + Docker build on push); a shared cache (Redis) for several API instances; a hosted demo with a server-side key and request caps; smarter no-AI parsing (recognising well-known author surnames); edition-level matching for edition words.

## 23. Known limitations

- **Open Library is the source of truth**: coverage, data quality and speed depend on it. A query it hasn't seen recently can be slow; the budget turns that into a 504 with "please try again" (a repeat is usually fast).
- **Without Gemini**, the parser can't tell titles from authors: `dickens` ranks a biography titled *Dickens* first (exact title). The banner makes the degraded mode visible.
- **Works, not editions**: edition words are recognised and shown, never used to pick an edition.
- **Gemini free tier**: per-project limits; when hit, searches degrade rather than fail.
- **Gemini's wording varies** between runs; the ranking does not (unless re-rank is on, and then only within tiers).
- **Glisse is young** (first published October 2026, one maintainer): pinned; Firefox modals are opaque.
- **In-memory caches** (Open Library responses, status) are per API instance and lost on restart.
- **Rate limiting is per IP**: users behind one NAT share a bucket.
