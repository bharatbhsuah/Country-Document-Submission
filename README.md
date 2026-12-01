# Country Document Submission API

A small ASP.NET Core backend for a fixed, country-scoped document workflow. It was built for the Country Document Submission take-home assignment: Country Editors create and submit documents for review, assigned Country Reviewers approve or return them, and Editors record distribution after approval.

## What it does

- Enforces a fixed workflow: `Draft` -> `PendingReview` -> `Approved` -> `Distributed`.
- Allows an assigned reviewer to return a pending submission. An Editor can replace the draft and resubmit it, creating a new review attempt.
- Creates an immutable document snapshot for every review submission. Earlier snapshots and attempts remain available after a revision.
- Restricts access by both role and country. A user can access only submissions in countries assigned to them.
- Records every workflow action in an append-only audit trail.
- Uses fictional development data only.

The solution is organized into Domain (workflow rules), Application (DTOs), Infrastructure (SQLite, EF Core migrations, seed data, and JWTs), API (controllers and authorization), and automated tests.

## Prerequisites

- .NET 10 SDK
- Windows: winget install Microsoft.DotNet.SDK.10
- Node.js and npm only if you want to run the optional React UI

## Run the API

```powershell
dotnet run --project src/CountryDocs.Api
```

In Development, startup applies the SQLite migration and seeds fictional users, countries, and recipients. Open Swagger at the URL printed by the application (normally `https://localhost:7165/swagger`).

`GET /health` and `POST /api/v1/auth/login` are anonymous. All other API routes require a Bearer token.

Example login request:

```json
{
  "email": "editor.no@example.test",
  "password": "Passw0rd!dev"
}
```

All seeded development users use `Passw0rd!dev`:

| Role | Users and country access |
| --- | --- |
| Country Editor | `editor.no@example.test` (NO), `editor.se@example.test` (SE), `editor.multi@example.test` (NO, SE) |
| Country Reviewer | `reviewer.no1@example.test` (NO), `reviewer.no2@example.test` (NO), `reviewer.se@example.test` (SE), `reviewer.dk@example.test` (DK) |

Countries: `NO` (Norway), `SE` (Sweden), and `DK` (Denmark).

## Run tests

```powershell
dotnet test
```

The test suite includes domain tests for state transitions and integration tests for the end-to-end workflow, revision history, snapshot immutability, authorization, validation, audit events, and concurrent reviewer decisions.

## API summary

| Method | Route | Access | Purpose |
| --- | --- | --- | --- |
| POST | `/api/v1/auth/login` | Anonymous | Get a development JWT |
| GET | `/api/v1/countries/{code}/reviewers` | Country Editor | List eligible reviewers |
| GET | `/api/v1/countries/{code}/recipients` | Country Editor | List country recipients |
| POST | `/api/v1/submissions` | Country Editor | Create a draft |
| GET | `/api/v1/submissions` | Authenticated, country-scoped | List submissions |
| GET | `/api/v1/submissions/{id}` | Authenticated, country-scoped | Get submission details |
| PUT | `/api/v1/submissions/{id}/draft-document` | Country Editor | Upload or replace a draft document |
| POST | `/api/v1/submissions/{id}/submit` | Country Editor | Create a snapshot and assign a reviewer |
| POST | `/api/v1/submissions/{id}/approve` | Assigned Country Reviewer | Approve the pending review |
| POST | `/api/v1/submissions/{id}/return` | Assigned Country Reviewer | Return it for revision |
| POST | `/api/v1/submissions/{id}/distribute` | Country Editor | Record distribution to a recipient |
| GET | `/api/v1/submissions/{id}/attempts` | Authenticated, country-scoped | View review history |
| GET | `/api/v1/submissions/{id}/snapshots/{snapshotId}/download` | Authenticated, country-scoped | Download an immutable snapshot |
| GET | `/api/v1/submissions/{id}/audit` | Authenticated, country-scoped | View the audit trail |

## Assumptions and trade-offs

- Each submission has one current PDF or DOCX draft. Files are limited to 10 MB and stored as SQLite BLOBs with SHA-256 hashes.
- A snapshot is copied at submission time, rather than when a draft is uploaded, so every review attempt retains exactly the document that was reviewed.
- Any Editor with access to the submission's country may upload, submit, or distribute; the audit trail records the acting user.
- Reviewer eligibility and country access are checked against database records, not only JWT claims.
- Distribution selects one country recipient, is terminal, and does not perform external delivery or notifications.
- JWT authentication and development credentials are deliberately simplified for local use. A production system would use an identity provider and managed secrets.
- SQLite BLOB storage keeps the exercise self-contained. Production storage should use object storage, antivirus scanning, retention policies, and access controls.

## Optional UI

The optional React/Vite client is in `ui`.

```powershell
npm --prefix ui install
npm --prefix ui run dev
```

It provides login, submission listing and filtering, draft upload, reviewer assignment, review decisions, distribution, snapshot downloads, and audit/history views.

## Next steps for production

- Store documents in object storage and scan uploads for malware.
- Replace development JWT authentication with a real identity provider.
- Add operational search, monitoring, metrics, tracing, and alerting.
- Use an outbox and delivery provider if distribution must trigger notifications.
- Review and update vulnerable dependencies before deployment.

## Bonus: AI-assisted document preparation

An AI-assisted tool could extract text from a repository of PDF and DOCX files, chunk it, generate embeddings, and store them with country, source, version, and access-scope metadata. When an Editor starts a decision document, retrieval would filter material by that Editor's country access. An LLM could then draft from a template and retrieved passages, with source citations.

The Editor would always review and edit the draft before uploading it through this workflow. The AI would never submit, approve, or distribute a document. Important risks include hallucination, cross-country data leakage, prompt injection in source documents, PII handling, cost, and latency.
