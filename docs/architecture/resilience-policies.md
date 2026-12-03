# Resilience Policies Specification

**Project:** Printer Repair System (`PrinterRepair.Diagnostics`, `PrinterRepair.BAH`, `PrinterRepair.Identification`)  
**Source Specifications:** `docs/architecture/aggregates-and-invariants.md`, `docs/architecture/stateDiagram-RepairTicket.md`, `docs/architecture/context-map.md`, `docs/architecture/fitness-functions.md`, `docs/architecture/rest-and-error-catalog.md`, `docs/contracts/openapi-bah.yaml`

---

## Stage 1: Diagrams of the 5-Layer Resilience Pipeline, Circuit Breaker, and Fallback

### Main Synchronous Service-to-Service Call
* **Caller:** `PrinterRepair.Diagnostics` (`CompleteRepairCommandHandler` → Outgoing Port `IBahBillingPort` → `HttpBahBillingAdapter`)
* **Target:** `PrinterRepair.BAH.Presentation` (`http://printerrepair-bah-api:8080`, `POST /api/v1/invoices`, `operationId: issueInvoice`)
* **Contract & SLO Reference:** `docs/contracts/openapi-bah.yaml` + `FF-07` (`p95 < 400 ms`, `5xx < 0.5%`, `0` duplicate invoices via `Idempotency-Key`)

### Timeout Budget Verification
For `PrinterRepair.Diagnostics` → `PrinterRepair.BAH.Presentation` (`POST /api/v1/invoices`):
* `AttemptTimeout` = `2.0 s`
* `MaxRetryAttempts` = `3` (up to $N_{\text{retries}} + 1 = 4$ total attempts)
* Exponential Backoff `BaseDelay` = `1.0 s` with `UseJitter = true` (max base pauses: $1.0\text{ s} + 2.0\text{ s} + 4.0\text{ s} = 7.0\text{ s}$)
* **Worst-case total time:** $(3 + 1) \times 2.0\text{ s} + (1.0\text{ s} + 2.0\text{ s} + 4.0\text{ s}) = 8.0\text{ s} + 7.0\text{ s} = 15.0\text{ s}$
* **`TotalRequestTimeout` = `16.0 s`** ($16.0\text{ s} > 15.0\text{ s}$ ✓), with `HttpClient.Timeout = Timeout.InfiniteTimeSpan` so `HttpClient` never races the Polly v8 pipeline.

---

### Diagram 1: 5-Layer Resilience Pipeline (`Diagnostics` → `BAH`)

```mermaid
flowchart TB
    Caller["PrinterRepair.Diagnostics.Application<br/>CompleteRepairCommandHandler<br/>Generates fixed Idempotency-Key (UUID) BEFORE pipeline<br/>Propagates CancellationToken ct"]
    Port["Outgoing Port: IBahBillingPort<br/>IssueInvoiceAsync(ticketId, clientId, taxId, model, Money, idempotencyKey, ct)"]

    subgraph Pipeline["PrinterRepair.Diagnostics.Infrastructure — HttpBahBillingAdapter (Polly v8 Pipeline, Outside → Inside)"]
        direction TB
        L1["1. Fallback (Outermost)<br/>Catches BrokenCircuitException, TimeoutRejectedException, or final 5xx<br/>Store & Forward: persist PendingBilling locally → return HTTP 202 Accepted<br/>(Keeps repair completion unblocked; syncs when BAH recovers)"]
        L2["2. TotalRequestTimeout<br/>Budget: 16.0 s &gt; (3 + 1) × 2.0 s + (1.0 + 2.0 + 4.0) s = 15.0 s<br/>HttpClient.Timeout = Timeout.InfiniteTimeSpan"]
        L3["3. Retry + Exponential Backoff + Jitter<br/>MaxRetryAttempts = 3 | BaseDelay = 1.0 s | UseJitter = true<br/>Reuses identical Idempotency-Key header on every retry<br/>---<br/>ShouldHandle = TRUE (Retry): 502, 503, 504, 408, 429 (Retry-After),<br/>HttpRequestException, TimeoutRejectedException, 409 (idempotency.request_in_progress)<br/>ShouldHandle = FALSE (0 Retries): 400 (validation.contract_violation), 401/403,<br/>404 (bah.billing_profile_not_found), 409 (bah.invoice_already_exists),<br/>422 (idempotency.payload_mismatch, bah.invalid_currency, bah.invalid_tax_id)"]
        L4["4. Circuit Breaker + Bulkhead<br/>Circuit Breaker: SamplingDuration = 30 s | MinimumThroughput = 10<br/>FailureRatio = 50% | BreakDuration = 8.0 s (same ShouldHandle as Retry)<br/>When OPEN → BrokenCircuitException in 0 ms (not in Retry.ShouldHandle)<br/>Bulkhead: PermitLimit = 40 parallel | QueueLimit = 20"]
        L5["5. AttemptTimeout (Innermost)<br/>Single-try limit: 2.0 s<br/>Cancels hanging HTTP socket → TimeoutRejectedException (+1 CB failure)"]

        L1 --> L2 --> L3 --> L4 --> L5
    end

    Target["PrinterRepair.BAH.Presentation<br/>http://printerrepair-bah-api:8080<br/>POST /api/v1/invoices (operationId: issueInvoice)<br/>Required Header: Idempotency-Key (UUID)<br/>Responses: 201 Created | 400/404/409/422/503 ProblemDetails (RFC 9457)"]

    Caller -->|"Fixed Idempotency-Key = K1"| Port
    Port --> L1
    L5 -->|"HTTP POST + Idempotency-Key: K1"| Target
```

---

### Diagram 2: Circuit Breaker Lifecycle (`Closed → Open → Half-Open`) and Fallback Flow

```mermaid
sequenceDiagram
    participant Handler as CompleteRepairCommandHandler<br/>(Diagnostics.Application)
    participant Fallback as 1. Fallback<br/>(Store and Forward)
    participant Retry as 2-3. TotalTimeout (16s)<br/>+ Retry (3x, Jitter)
    participant CB as 4. Circuit Breaker<br/>(30s, Min 10, 50%, Break 8.0s)
    participant Attempt as 5. AttemptTimeout<br/>(2.0 s)
    participant BAH as PrinterRepair.BAH.Presentation<br/>(POST /api/v1/invoices)

    Note over Handler,BAH: Phase 1 - Circuit CLOSED: BAH freezes or fails, Retry reuses Idempotency-Key = K1
    Handler->>Fallback: IssueInvoiceAsync(ticket-1, 450.00 PLN, IdempotencyKey = K1)
    Fallback->>Retry: Enter pipeline (total clock t = 0.0 s)

    Retry->>CB: Try 1 (Idempotency-Key: K1)
    CB->>Attempt: Forward (State = CLOSED)
    Attempt->>BAH: POST /api/v1/invoices (Idempotency-Key: K1)
    Note over BAH: BAH hangs longer than 2.0 s
    Attempt-->>CB: TimeoutRejectedException at t = 2.0 s (+1 failure)
    CB-->>Retry: TimeoutRejectedException (IsRetriable = true)

    Note over Retry: Exponential Backoff + Jitter (~1 s)
    Retry->>CB: Try 2 (SAME Idempotency-Key: K1)
    CB->>Attempt: Forward (State = CLOSED)
    Attempt->>BAH: POST /api/v1/invoices (Idempotency-Key: K1)
    BAH-->>Attempt: HTTP 503 Service Unavailable (ProblemDetails: bah.service_unavailable)
    Attempt-->>CB: HTTP 503 (+1 failure)
    CB-->>Retry: HTTP 503 (IsRetriable = true)

    Note over Retry: Exponential Backoff + Jitter (~2 s)
    Retry->>CB: Try 3 (SAME Idempotency-Key: K1)
    CB->>Attempt: Forward (State = CLOSED)
    Attempt->>BAH: POST /api/v1/invoices (Idempotency-Key: K1)
    BAH-->>Attempt: HTTP 503 Service Unavailable
    Attempt-->>CB: HTTP 503 (+1 failure)

    Note over CB: Phase 2 - Threshold crossed in 30 s window<br/>calls >= 10 (MinimumThroughput) AND failures >= 50% (FailureRatio)<br/>Transition: CLOSED -> OPEN (BreakDuration = 8.0 s)

    CB-->>Retry: HTTP 503
    Retry-->>Fallback: Retries exhausted / BrokenCircuitException
    Fallback-->>Handler: Store and Forward: mark ticket-1 PendingBilling (202 Accepted)

    Note over Handler,BAH: Phase 3 - Circuit OPEN: Next call fails fast in 0 ms without touching network
    Handler->>Fallback: IssueInvoiceAsync(ticket-2, 320.00 PLN, IdempotencyKey = K2)
    Fallback->>Retry: Enter pipeline
    Retry->>CB: Try 1 (Idempotency-Key: K2)
    CB-->>Retry: BrokenCircuitException in 0 ms (ZERO HTTP calls)
    Note over Retry: BrokenCircuitException is NOT in Retry.ShouldHandle -> stops immediately
    Retry-->>Fallback: BrokenCircuitException (0 ms)
    Fallback-->>Handler: Store and Forward: mark ticket-2 PendingBilling (202 Accepted)

    Note over CB: Phase 4 - BreakDuration (8.0 s) expires -> Transition: OPEN -> HALF-OPEN
    Handler->>Fallback: IssueInvoiceAsync(ticket-3, 190.00 PLN, IdempotencyKey = K3)
    Fallback->>Retry: Enter pipeline
    Retry->>CB: Allow 1 Probe Request (Idempotency-Key: K3)
    CB->>Attempt: Forward probe (State = HALF-OPEN)
    Attempt->>BAH: POST /api/v1/invoices (Idempotency-Key: K3)

    alt Probe succeeds (HTTP 201 Created)
        BAH-->>Attempt: HTTP 201 Created (ServiceInvoiceDto)
        Attempt-->>CB: Success (2xx)
        Note over CB: Transition: HALF-OPEN -> CLOSED<br/>Normal traffic resumes, PendingBilling tickets sync in background
        CB-->>Handler: ServiceInvoiceDto (Invoice issued)
    else Probe fails (HTTP 503 or AttemptTimeout 2.0 s)
        BAH-->>Attempt: HTTP 503 / TimeoutRejectedException
        Attempt-->>CB: Failure
        Note over CB: Transition: HALF-OPEN -> OPEN<br/>Reset BreakDuration = 8.0 s
        CB-->>Fallback: BrokenCircuitException
        Fallback-->>Handler: Store and Forward: mark ticket-3 PendingBilling (202 Accepted)
    end
```

---

## Resilience Policy Matrix Across All Outgoing Ports

| Pipeline Parameter | `Diagnostics` → `BAH`<br/>(`POST /api/v1/invoices`) | `Diagnostics` → `Legacy Parts Supplier`<br/>(`POST /legacy/parts/order`, ACL) | `Diagnostics` → `Identification`<br/>(`GET /api/v1/clients/{id}`) | `BAH` → `Stripe Gateway`<br/>(`POST /api/v1/invoices/{id}/payments`) |
| :--- | :--- | :--- | :--- | :--- |
| **Outgoing Port** | `IBahBillingPort` | `IPartsSupplierPort` | `IClientIdentificationPort` | `IPaymentGatewayPort` |
| **Idempotency** | Required `Idempotency-Key` UUID header (created before Retry) | Deterministic `Idempotency-Key` / order reference passed before Retry | `GET` (safe & idempotent per RFC 9110) | Required `Idempotency-Key` UUID header (created before Retry) |
| **5. `AttemptTimeout`** | `2.0 s` | `3.0 s` | `0.6 s` | `2.0 s` |
| **4a. Bulkhead (`Permit / Queue`)** | `40 / 20` | `20 / 10` | `60 / 30` | `40 / 20` |
| **4b. Circuit Breaker** | `50%` in `30 s`, Min: `10`, Break: `8.0 s` | `50%` in `30 s`, Min: `10`, Break: `8.0 s` | `50%` in `20 s`, Min: `20`, Break: `8.0 s` | `50%` in `30 s`, Min: `10`, Break: `8.0 s` |
| **3a. Retry (Backoff + Jitter)** | `3` retries (`Base: 1.0 s`, `UseJitter: true`) | `2` retries (`Base: 1.0 s`, `UseJitter: true`) | `2` retries (`Base: 0.2 s`, `UseJitter: true`) | `3` retries (`Base: 1.0 s`, `UseJitter: true`) |
| **3b. `ShouldHandle` (Transient vs Excluded)** | **Retry:** `502`, `503`, `504`, `408`, `429`, timeouts, network, `409 (idempotency.request_in_progress)`.<br/>**Exclude (0 retries):** `400 (validation.contract_violation)`, `401/403`, `404 (bah.billing_profile_not_found)`, `409 (bah.invoice_already_exists)`, `422 (idempotency.payload_mismatch, bah.invalid_currency, bah.invalid_tax_id)`. | **Retry:** `502`, `503`, `504`, `408`, `429`, timeouts, network.<br/>**Exclude (0 retries):** `400`, `404`, `422`, `ERR_CD = -10` (`diagnostics.insufficient_stock`), `ERR_CD = -20` (`diagnostics.obsolete_part`). | **Retry:** `502`, `503`, `504`, `408`, `429`, timeouts, network.<br/>**Exclude (0 retries):** `400`, `404` (`identification.client_not_found`). | **Retry:** `502`, `503`, `504`, `408`, `429`, timeouts, network.<br/>**Exclude (0 retries):** `400`, `404`, `422` (`bah.insufficient_funds`, `bah.invoice_unpaid_handover_forbidden`, `idempotency.payload_mismatch`). |
| **2. `TotalRequestTimeout`** | `16.0 s` ($> 4 \times 2.0 + 7.0 = 15.0\text{ s}$) | `13.0 s` ($> 3 \times 3.0 + 3.0 = 12.0\text{ s}$) | `2.8 s` ($> 3 \times 0.6 + 0.6 = 2.4\text{ s}$) | `16.0 s` ($> 4 \times 2.0 + 7.0 = 15.0\text{ s}$) |
| **1. Fallback** | **Store & Forward:** mark repair `PendingBilling` locally (`HTTP 202 Accepted`) and retry in background | **Store & Forward:** queue reorder (`PendingSupplierOrder`) or propagate `PartsSupplierIntegrationException` (`503 + Retry-After: 8`) | **Stale Cache Fallback:** return last cached client/printer snapshot | **Controlled Fail Fast:** `HTTP 503 Service Unavailable` + `Retry-After: 8` + RFC 9457 `ProblemDetails` (`bah.payment_gateway_unavailable`) — never fake `authorized` |
