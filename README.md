# ttt-monolith

Frontend and backend for a monolithic, self-hosted Cube4 and TTTesseract server: 3D tic-tac-toe on a 4×4×4 cube for three players, invented with the bros. It starts as a monolith and will later be split into microservices with the strangler pattern (M321).

- **Cube4**: four in a row on a 4×4×4 cube, 3 players (X, O, Δ).
- **TTTesseract**: Cube4 plus 6 diagonal panes (an X seen from the top, front and side). A cell belongs to whoever holds most of its copies; a tie makes it a wildcard for all three players.

## What's in here

```
src/Cube4.Engine/      Game rules (C#): geometry, notation, placements, bots. No ASP.NET, no I/O.
src/Cube4.Api/         ASP.NET Core 10 minimal API, Native AOT. Serves the web app from wwwroot/.
  Endpoints/           HTTP endpoints, one file per area
  Services/            Auth (BCrypt, JWT), rooms and games, OpenSkill rating
  Persistence/         SQLite: connection, migrations, repositories (hand-written SQL)
  Realtime/            Live rooms in memory, SSE subscribers
  Events/              IGameEvents (in memory now, RabbitMQ later)
  Background/          Bot turns, grace timers and other clocks
tests/                 xUnit: engine rules and API integration tests
testdata/vectors.json  Shared test vectors, replayed by both the C# and the TypeScript engine
web/                   SvelteKit single-page app (Svelte 5, TypeScript)
```

## Running it

### With Docker

```sh
echo "CUBE4_JWT_KEY=$(openssl rand -hex 32)" > .env
docker compose up -d --build
```

The app is on http://localhost:8080. The SQLite database lives in the `cube4-data` volume.

### For development

You need the .NET 10 SDK and Node 22.

```sh
# Terminal 1: the API on http://localhost:5080
cd src/Cube4.Api
dotnet run

# Terminal 2: the web app on http://localhost:5173 (proxies /api to the API)
cd web
npm install
npm run dev
```

Without `CUBE4_JWT_KEY` the API uses a random key and logs a warning: everyone is logged out when it restarts.

### Tests

```sh
dotnet test Cube4.slnx                 # engine + API integration tests
cd web && npm test && npm run check    # TypeScript engine + type check
```

To regenerate the shared test vectors after a rules change: `CUBE4_WRITE_VECTORS=1 dotnet test tests/Cube4.Engine.Tests`.

### Native AOT

```sh
dotnet publish src/Cube4.Api -c Release -r linux-x64 -o publish
```

Trim and AOT warnings are errors, so a reflection-based library fails the build instead of failing at runtime. The binary is about 21 MB, plus `libe_sqlite3.so`. Keep the default instruction set: the HP T630's AMD GX-420GI has no AVX2.

## Configuration

| Variable | Default | Purpose |
| --- | --- | --- |
| `CUBE4_JWT_KEY` | random | JWT signing key, at least 32 bytes |
| `ConnectionStrings__Sqlite` | `Data Source=cube4.db` | Database file (`/data/cube4.db` in Docker) |
| `Game__GraceSeconds` | `60` | Time a disconnected player has to come back |
| `Game__BotDelayMs` | `500` | Pause before a bot moves |
| `Game__AdjournedExpiryDays` | `7` | Adjourned games not resumed by then close with no result |
| `Auth__BcryptWorkFactor` | `11` | BCrypt cost: measure a login on your server and aim for about 250 ms |
| `ForwardedHeaders__KnownProxy` | empty | Reverse proxy IP(s), comma-separated, so rate limits see real client IPs |
| `RateLimits__Enabled` | `true` | Turn off only for tests |

Behind a reverse proxy, turn off response buffering for `/api/rooms/*/events` and `/api/lobby/events` (Server-Sent Events), for nginx `proxy_buffering off;`. The app also sends `X-Accel-Buffering: no`.

## Coordinates and notation

Cells are 0-based `(x, y, z)` with the origin at the bottom-left of the first grid: x left → right, y bottom → top, z = layer (layer 1 is the bottom). Cube4 moves are written `xyz` (`310`), TTTesseract moves `pane:xyz` (`T1:120`). The header has a Cube4-only toggle to Imperial, the old paper notation `zxy` with y counted from the top (`310` is `032`).

## API

The OpenAPI document is at `/openapi/v1.json`. Updates for a room stream as Server-Sent Events from `/api/rooms/{code}/events` (events `snapshot`, `seat`, `started`, `move`, `adjourn`, `adjourned`, `resumed`, `ended`); the browser reads them with `fetch` so the token stays in the `Authorization` header.

## Notes on the spec

- Request validation is hand-written in the services rather than using .NET 10's validation generator: it keeps error codes exact and avoids another source generator.
- The web app's API types (`web/src/lib/api/types.ts`) are written by hand instead of generated with openapi-typescript, so the build needs no running server.
- Waiting rooms are closed when the server restarts; playing and adjourned games are rebuilt from their stored moves.
- AI players implement `IAiPlayer` (`src/Cube4.Engine/Ai`). Add a model by implementing it and registering it in `Program.cs`.
