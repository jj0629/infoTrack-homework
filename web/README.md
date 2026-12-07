# Find That Book — web

React + TypeScript (Vite) frontend, styled with [Glisse](https://glisse.kelvinzhang.ca) (Liquid Glass components, pinned to 1.0.2).

```bash
npm install
npm run dev     # http://localhost:5173 — /api is proxied to the .NET API on :5190 (start it first)
npm test        # unit tests (Vitest + React Testing Library)
npm run lint    # oxlint
npm run build   # type-check and production build into dist/
```

Set `API_URL` to point the dev proxy at a different API address.
