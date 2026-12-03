# REST Resource Catalog, Idempotency-Key Architecture & RFC 9457 Error Catalog

**Project:** Printer Repair System (`PrinterRepair.Diagnostics`, `PrinterRepair.BAH`, `PrinterRepair.Identification`)  
**Source Specifications:** `docs/architecture/aggregates-and-invariants.md`, `docs/architecture/stateDiagram-RepairTicket.md`, `docs/architecture/context-map.md`, `docs/architecture/fitness-functions.md`, `docs/contracts/openapi-bah.yaml`

---

## Stage 1: REST Resource Catalog & State Machine Transitions

### 1. Endpoint Catalog (`PrinterRepair.Diagnostics` & `PrinterRepair.BAH`)

All state transitions from `stateDiagram-RepairTicket.md` and `openapi-bah.yaml` are modeled as noun-based intention sub-resources (Richardson Maturity Model Level 2/3) rather than anemic full-entity `PUT` endpoints.

| Microservice | HTTP Method & URI Path (`/api/v1/...`) | CQRS Command / Query | Required Initial State → Target State | Success Code | Safe? | Idempotent? |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **`PrinterRepair.Diagnostics`** | `POST /api/v1/tickets` | `CreateRepairTicketCommand` | *(none)* → `Submitted` | `201 Created` *(+ `Location: /api/v1/tickets/{ticketId}`)* | No | Through `Idempotency-Key` |
| **`PrinterRepair.Diagnostics`** | `GET /api/v1/tickets` | `GetAllRepairTicketsQuery` | Read-only *(no state change)* | `200 OK` | Yes | Yes *(by definition)* |
| **`PrinterRepair.Diagnostics`** | `GET /api/v1/tickets/{ticketId}` | `GetRepairTicketByIdQuery` | Read-only *(no state change)* | `200 OK` | Yes | Yes *(by definition)* |
| **`PrinterRepair.Diagnostics`** | `POST /api/v1/tickets/{ticketId}/estimates` | `IssueEstimateCommand` | `Submitted` → `EstimateIssued` *(or `Rejected` if > 1000 PLN)* | `200 OK` | No | Through `Idempotency-Key` |
| **`PrinterRepair.Diagnostics`** | `POST /api/v1/tickets/{ticketId}/estimate-approval` | `ApproveEstimateCommand` | `Submitted` / `EstimateIssued` → `EstimateApproved` | `200 OK` | No | Through `Idempotency-Key` |
| **`PrinterRepair.Diagnostics`** | `POST /api/v1/tickets/{ticketId}/completion` | `CompleteRepairCommand` | `EstimateApproved` → `Completed` *(defers to `PendingBilling` if BAH is unavailable)* | `200 OK` / `202 Accepted` | No | Through `Idempotency-Key` |
| **`PrinterRepair.Diagnostics`** | `DELETE /api/v1/tickets/{ticketId}` | `DeleteRepairTicketCommand` | `Submitted` / `EstimateIssued` / `Rejected` → *(deleted)* | `204 No Content` | No | Yes *(by definition, RFC 9110 §9.2.2)* |
| **`PrinterRepair.BAH`** | `POST /api/v1/invoices` | `IssueInvoiceCommand` | *(none)* → `Issued` | `201 Created` *(+ `Location: /api/v1/invoices/{invoiceId}`)* | No | Through `Idempotency-Key` |
| **`PrinterRepair.BAH`** | `GET /api/v1/invoices/{invoiceId}` | `GetInvoiceByIdQuery` | Read-only *(no state change)* | `200 OK` | Yes | Yes *(by definition)* |
| **`PrinterRepair.BAH`** | `POST /api/v1/invoices/{invoiceId}/payments` | `RecordInvoicePaymentCommand` | `Issued` / `StorageFeeApplied` → `Paid` | `200 OK` | No | Through `Idempotency-Key` |
| **`PrinterRepair.BAH`** | `POST /api/v1/invoices/{invoiceId}/handovers` | `ConfirmHardwareHandoverCommand` | `Paid` → `HandedOver` | `200 OK` | No | Through `Idempotency-Key` |

#### Optional RMM Level 3 (HATEOAS) Example (`GET /api/v1/tickets/{ticketId}`)
When a ticket is in `EstimateApproved`, the server exposes only the legal transitions so UI clients never duplicate domain state-machine rules:

```json
{
  "id": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
  "clientId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "printerModel": "HP LaserJet Pro M404dn",
  "status": "EstimateApproved",
  "estimatedCost": 450.00,
  "_links": {
    "self": { "href": "/api/v1/tickets/7c9e6679-7425-40de-944b-e07fc1f90ae7", "method": "GET" },
    "complete": { "href": "/api/v1/tickets/7c9e6679-7425-40de-944b-e07fc1f90ae7/completion", "method": "POST" }
  }
}
```
*(Notice that `delete` and `approve` are omitted because `RepairTicket` forbids deleting an approved ticket and re-approving a completed ticket.)*

---

### 2. Collection Query, Pagination & API Style Choice

#### Collection Pagination Specification: `GET /api/v1/tickets`
* **Paging strategy:** **Keyset (Cursor) Pagination** over `(CreatedAtUtc DESC, Id DESC)`. Unlike `OFFSET / FETCH`, cursor pagination maintains stable `O(log N)` SQL index seeks and prevents duplicate or skipped tickets when technicians continuously submit new repairs into the live queue.
* **Query parameters:**
  * `status` *(optional)* — filter by `Submitted`, `EstimateIssued`, `EstimateApproved`, `Rejected`, or `Completed`.
  * `clientId` *(optional, UUID)* — filter tickets belonging to a specific `ClientAccountId`.
  * `sortBy` *(optional, default `createdAt`)* — allowed values: `createdAt`, `status`.
  * `sortDir` *(optional, default `desc`)* — allowed values: `asc`, `desc`.
  * `pageSize` *(optional, default `20`, hard cap `maxPageSize = 100`)* — values `> 100` or `< 1` return `400 Bad Request` (`validation.contract_violation`).
  * `cursor` *(optional, opaque Base64URL token)* — continuation token returned as `nextCursor` by the previous page.
* **JSON Response Envelope (`200 OK`):**

```json
{
  "items": [
    {
      "id": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
      "clientId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "printerModel": "HP LaserJet Pro M404dn",
      "status": "EstimateApproved",
      "estimatedCost": 450.00
    }
  ],
  "pageSize": 20,
  "hasNextPage": true,
  "nextCursor": "MjAyNi0xMS0yN1QxMDoxNTowMFp8N2M5ZTY2NzktNzQyNS00MGRlLTk0NGItZTA3ZmMxZjkwYWU3"
}
```

#### API Style Selection: REST vs. gRPC vs. GraphQL in `PrinterRepair`
* **REST + OpenAPI 3.1 (Default):** Used for `PrinterRepair.Diagnostics` ↔ `PrinterRepair.BAH` (`/api/v1/invoices`) and front-desk endpoints where explicit HTTP semantics (`201`, `202`, `204`, `409`, `422`, `503`), caching, `Idempotency-Key`, and RFC 9457 `ProblemDetails` are essential.
* **When to consider gRPC:** For high-frequency, low-latency internal service-to-service binary RPC inside Docker/Kubernetes — for example, high-volume synchronous `Diagnostics` → `Identification` client/printer eligibility checks or streaming diagnostic calibration telemetry from workshop test benches.
* **When to consider GraphQL:** For a Back-Office / Technician Portal BFF (Backend for Frontend) that needs to compose a single repair overview screen combining `ClientAccount` (`Identification`), `RepairTicket` (`Diagnostics`), and `ServiceInvoice` (`BAH`) without over-fetching or making multiple waterfall REST round-trips from the browser.

---

## Stage 2: Server-Side `Idempotency-Key` Execution Architecture

**Protected Operation:** `POST /api/v1/invoices` (`PrinterRepair.BAH.Presentation`, `operationId: issueInvoice`) called by `PrinterRepair.Diagnostics` after completing a repair.

### 1. Four-Path Execution Flow (`sequenceDiagram`)

```mermaid
sequenceDiagram
    participant Client as PrinterRepair.Diagnostics<br/>(HttpBahBillingAdapter)
    participant Filter as IdempotencyFilter / Middleware<br/>(BAH.Presentation)
    participant Db as BAH Database<br/>(bah.IdempotentRequests + bah.ServiceInvoices)
    participant Handler as IssueInvoiceCommandHandler<br/>(BAH.Application)

    Client->>Filter: POST /api/v1/invoices<br/>Header: Idempotency-Key = K1, Body = JSON (450.00 PLN)
    Note over Filter: Compute SHA-256(RequestBody) → HashA
    Filter->>Db: SELECT * FROM bah.IdempotentRequests<br/>WHERE IdempotencyKey = K1 AND RequestPath = '/api/v1/invoices'

    alt Path 1: Record DOES NOT EXIST (First call with key K1)
        Filter->>Db: INSERT bah.IdempotentRequests<br/>(Key = K1, Hash = HashA, Status = InProgress)
        Filter->>Handler: Execute IssueInvoiceCommand
        Handler->>Db: Single local SQL transaction (BEGIN TRAN ... COMMIT):<br/>1. INSERT bah.ServiceInvoices (Issued, 450.00 PLN)<br/>2. UPDATE bah.IdempotentRequests (Status = Completed, Code = 201, Body = ResultJson)
        Db-->>Filter: Committed atomically
        Filter-->>Client: HTTP 201 Created (Body = ServiceInvoiceDto JSON)
    else Path 2: Record EXISTS, Status == Completed AND Hash == HashA (Safe retry)
        Note over Filter: IssueInvoiceCommandHandler is NOT executed!
        Filter-->>Client: HTTP 201 Created (Saved Body = ResultJson)<br/>Header: Idempotent-Replayed: true
    else Path 3: Record EXISTS, Status == InProgress (Parallel race)
        Note over Filter: First request is still executing!
        Filter-->>Client: HTTP 409 Conflict (ProblemDetails: idempotency.request_in_progress)<br/>Header: Retry-After: 2
    else Path 4: Record EXISTS, Hash != HashA (Same key reused with different parameters)
        Note over Filter: Payload mismatch detected (e.g. different totalAmount or repairTicketId)
        Filter-->>Client: HTTP 422 Unprocessable Entity (ProblemDetails: idempotency.payload_mismatch)
    end
```

### 2. `bah.IdempotentRequests` Data Model (Same Database & Schema as `bah.ServiceInvoices`)

Storing `bah.IdempotentRequests` inside the `bah` database schema allows committing both the new `ServiceInvoice` row and the `Completed` idempotency record in a **single local ACID transaction** (`SaveChangesAsync()`), eliminating the split-brain window where an invoice is saved but the idempotency record is lost.

| Column | SQL Server Type | Constraints & Purpose |
| :--- | :--- | :--- |
| `IdempotencyKey` | `UNIQUEIDENTIFIER` | `NOT NULL`, Composite `PK` (with `RequestPath`) — UUID from `Idempotency-Key` header |
| `RequestPath` | `NVARCHAR(200)` | `NOT NULL`, Composite `PK` — e.g. `/api/v1/invoices` |
| `RequestPayloadHash` | `CHAR(64)` | `NOT NULL` — lowercase hex SHA-256 hash of canonical JSON request body |
| `Status` | `NVARCHAR(20)` | `NOT NULL` — `InProgress` or `Completed` |
| `ResponseStatusCode` | `INT` | `NULL` while `InProgress`; `201` / `200` when `Completed` |
| `ResponseBodyJson` | `NVARCHAR(MAX)` | `NULL` while `InProgress`; exact serialized JSON response body when `Completed` |
| `CreatedAtUtc` | `DATETIME2` | `NOT NULL` — UTC timestamp when the key was first received |
| `ExpiresAtUtc` | `DATETIME2` | `NOT NULL`, indexed for cleanup — TTL = `CreatedAtUtc + 24 hours` |

### 3. Client-Side `Idempotency-Key` Generation Rule (for `AGENTS.md`)

> **Mandatory Rule:** In `PrinterRepair.Diagnostics`, the `Idempotency-Key` UUID for `IBahBillingPort.IssueInvoiceAsync(...)` MUST be created **before** entering the Polly v8 Retry loop — either supplied by `CompleteRepairCommand` or derived deterministically from the business operation (`RepairTicketId` + billing attempt). **NEVER** call `Guid.NewGuid()` inside `HttpBahBillingAdapter.IssueInvoiceAsync(...)` or any retried delegate; doing so produces a brand-new key on every retry and causes `BAH` to treat retries as separate invoices (duplicate billing).

---

## Stage 3: RFC 9457 (`ProblemDetails`) Error Catalog & Retry Classification

All non-2xx responses across `PrinterRepair.Diagnostics` and `PrinterRepair.BAH` return `Content-Type: application/problem+json` with `type` (`https://printerrepair.local/errors/{errorCode}`), `title`, `status`, `detail`, `instance`, `errorCode`, and `traceId` (plus `errors` on `400`).

| `errorCode` | Domain Exception / Cause | Microservice | HTTP Status | `IsRetriable`? |
| :--- | :--- | :--- | :--- | :--- |
| `validation.contract_violation` | OpenAPI JSON Schema / DTO format violation, missing `Idempotency-Key`, invalid `pageSize` | All | `400 Bad Request` | **No** |
| `diagnostics.repair_ticket_not_found` | `RepairTicketNotFoundException` | `Diagnostics` | `404 Not Found` | **No** |
| `diagnostics.invalid_ticket_state` | `InvalidRepairTicketStateException` (`CompleteRepair` while `Submitted`, `ApproveEstimate` while `Completed`) | `Diagnostics` | `409 Conflict` | **No** |
| `diagnostics.repair_ticket_deletion_forbidden` | `RepairTicketDeletionForbiddenException` (deleting `EstimateApproved` / `Completed` ticket) | `Diagnostics` | `409 Conflict` | **No** |
| `diagnostics.calibration_failed` | `CalibrationFailedException` (final calibration test failed) | `Diagnostics` | `422 Unprocessable Entity` | **No** |
| `repair.unsupported_model` | `UnsupportedPrinterModelException` | `Diagnostics` | `422 Unprocessable Entity` | **No** |
| `repair.beyond_economic_repair` | `BeyondEconomicRepairException` (estimate > 1000 PLN) | `Diagnostics` | `422 Unprocessable Entity` | **No** |
| `repair.invalid_diagnostic_note` | `InvalidDiagnosticNoteException` | `Diagnostics` | `422 Unprocessable Entity` | **No** |
| `diagnostics.insufficient_stock` | `InsufficientStockException` (local stock or supplier `ERR_CD = -10`) | `Diagnostics` | `422 Unprocessable Entity` | **No** |
| `diagnostics.obsolete_part` | `ObsoletePartException` (supplier `ERR_CD = -20`) | `Diagnostics` | `422 Unprocessable Entity` | **No** |
| `diagnostics.invalid_currency` / `invalid_price` / `invalid_quantity` / `currency_mismatch` | Value Object invariant violations (`Money`, `PartQuantity`) | `Diagnostics` | `422 Unprocessable Entity` | **No** |
| `bah.billing_profile_not_found` | Client billing profile missing when issuing invoice (`openapi-bah.yaml`) | `BAH` | `404 Not Found` | **No** |
| `bah.invoice_not_found` | Requested `ServiceInvoiceId` does not exist | `BAH` | `404 Not Found` | **No** |
| `bah.invoice_already_exists` | Invoice already exists for the given `RepairTicketId` | `BAH` | `409 Conflict` | **No** |
| `idempotency.request_in_progress` | Parallel request with same `Idempotency-Key` still running (`Retry-After: 2`) | All | `409 Conflict` | **Yes** *(after `Retry-After`)* |
| `idempotency.payload_mismatch` | Same `Idempotency-Key` reused with a different SHA-256 request payload | All | `422 Unprocessable Entity` | **No** |
| `bah.invalid_currency` | Unsupported billing currency (only `PLN` allowed) | `BAH` | `422 Unprocessable Entity` | **No** |
| `bah.invalid_tax_id` | Invalid Polish NIP checksum (`TaxId` VO) | `BAH` | `422 Unprocessable Entity` | **No** |
| `bah.invoice_unpaid_handover_forbidden` | `UnpaidInvoiceReleaseException` (hardware release attempted while `IsPaid == false`) | `BAH` | `422 Unprocessable Entity` | **No** |
| `bah.premature_storage_fee` | `PrematureStorageFeeException` (storage fee applied before 14 free days elapsed) | `BAH` | `422 Unprocessable Entity` | **No** |
| `bah.insufficient_funds` | Payment gateway declined card authorization | `BAH` | `422 Unprocessable Entity` | **No** |
| `bah.service_unavailable` | BAH database or billing subsystem temporarily unavailable | `BAH` | `503 Service Unavailable` | **Yes** *(with `Idempotency-Key`)* |
| `bah.payment_gateway_unavailable` | External Stripe gateway timed out or Circuit Breaker is Open (`Retry-After: 15`) | `BAH` | `503 Service Unavailable` | **Yes** *(with `Idempotency-Key`)* |

### Example RFC 9457 `ProblemDetails` Responses

#### Example 1 — Domain Invariant Violation (`HTTP 422 Unprocessable Entity`)
```json
{
  "type": "https://printerrepair.local/errors/bah.invoice_unpaid_handover_forbidden",
  "title": "Billing business rule violation",
  "status": 422,
  "detail": "Repaired printer hardware cannot be released until service invoice 'a1b2c3d4-e5f6-7890-abcd-ef1234567890' is fully paid.",
  "instance": "/api/v1/invoices/a1b2c3d4-e5f6-7890-abcd-ef1234567890/handovers",
  "errorCode": "bah.invoice_unpaid_handover_forbidden",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"
}
```

#### Example 2 — Contract Validation Failure (`HTTP 400 Bad Request`)
```json
{
  "type": "https://printerrepair.local/errors/validation.contract_violation",
  "title": "Contract input validation failed",
  "status": 400,
  "detail": "One or more request fields violate the OpenAPI 3.1 contract constraints.",
  "instance": "/api/v1/invoices",
  "errorCode": "validation.contract_violation",
  "traceId": "00-8a1b2c3d4e5f60718293a4b5c6d7e8f9-1122334455667788-01",
  "errors": {
    "totalAmount": ["The value must be greater than or equal to 0.01."],
    "buyerTaxId": ["The value must match a 10-digit Polish NIP (pattern ^[0-9]{10}$)."]
  }
}
```
