# Media Service

## Purpose

.NET 10 service responsible for record upload, compression, indexing, streaming, and downloads. It is deployed as a Docker image and relies on Identity plus PostgreSQL, Redis, and RabbitMQ.

## Solution structure

- `Media.API` exposes controllers, contracts, middleware, filters, hosted services, and HTTP-facing services.
- `Media.Application` contains application contracts, models, constants, extensions, and message consumers.
- `Media.Infrastructure` owns filesystem I/O, repositories, and external services.
- `Media.DBContext` owns EF Core models, extensions, and migrations.
- Register services in `Media.API/Extensions/ContainerBuilderExtensions.cs` in the method of their module. Background services, which repeat their work, derive from `PeriodicWorker`.
- `Media.Test` contains the tests; those in `Database` need PostgreSQL (`MEDIA_TEST_DATABASE`).

Controllers, contracts, models, types, constants, repositories, services, and tests are grouped by module below their layer, e.g. `Media.Infrastructure/Services/Ai`, and the namespace follows the folder:

| Module | Content |
| --- | --- |
| `Ai` | AI settings, jobs, suggestions, transcripts, semantic search |
| `Backup` | Backup of records to a folder |
| `ClientAccess` | Client settings, client data, favorites, groups, authorization |
| `Evaluation` | Statistics and play reports |
| `Federation` | Peers, rules, synchronization, audit |
| `Library` | Genres, artists, albums, languages, covers |
| `Livestreaming` | Livestreams, MediaMTX, Icecast, HLS |
| `Messaging` | Announcements |
| `Recordings` | Records, streaming, peaks, upload, index |
| `Sharing` | Share links, rules, queries, download pages |

Controllers only contain routing, permissions, the validation of the request, and the status codes. Everything else belongs to a service. Validate requests with an `IsValid()` method on the contract, if the client must receive a plain 400 as before. Admin endpoints need `[RequirePermission]`; endpoints shared by clients and admins need `[RequireAdminPermission]`, which does not affect clients.

Code used by several modules, e.g. settings or permissions, stays directly in the folder of its layer. `Media.DBContext/Models` stays flat, because the EF snapshot contains the full class names. Do not name a module like a class, e.g. `Records`, since the namespace would hide it.

Keep API contracts separate from infrastructure details. Media files are external state and must be handled with validation, bounded paths, authorization, and correct cleanup. Do not modify deployed migrations in place.

## Local commands

```bash
dotnet restore Media.sln
dotnet build Media.sln
dotnet test Media.sln
docker compose --env-file dev.env up --build -d
```

Create local appsettings from the provided template. Keep media volume paths, credentials, certificates, and environment files out of commits. Preserve authorization checks and message contracts when changing upload or processing workflows.

Update `mml.project/docs/setup/backend.mdx`, record concepts, or architecture documentation when media configuration, endpoints, processing, storage, streaming, or downloads change.

## graphify

This project has a knowledge graph at graphify-out/ with god nodes, community structure, and cross-file relationships.

Rules:
- For codebase questions, first run `graphify query "<question>"` when graphify-out/graph.json exists. Use `graphify path "<A>" "<B>"` for relationships and `graphify explain "<concept>"` for focused concepts. These return a scoped subgraph, usually much smaller than GRAPH_REPORT.md or raw grep output.
- If graphify-out/wiki/index.md exists, use it for broad navigation instead of raw source browsing.
- Read graphify-out/GRAPH_REPORT.md only for broad architecture review or when query/path/explain do not surface enough context.
- After modifying code, run `graphify update .` to keep the graph current (AST-only, no API cost).
