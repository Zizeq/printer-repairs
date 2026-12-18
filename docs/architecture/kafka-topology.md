# Event-Driven Architecture & Apache Kafka Topology Specification

**Project:** Printer Repair System (`PrinterRepair.Diagnostics`, `PrinterRepair.BAH`, `PrinterRepair.Identification`)  
**Source Specifications:** `docs/architecture/context-map.md`, `docs/architecture/stateDiagram-RepairTicket.md`, `docs/architecture/rest-and-error-catalog.md`, `docs/architecture/resilience-policies.md`, `docs/contracts/openapi-bah.yaml`

---

## 1. Process Workflow Diagram (`CompleteRepair` → Billing & History)

The diagram below shows the end-to-end asynchronous flow across **`PrinterRepair.Diagnostics`**, **`PrinterRepair.BAH`**, and **`PrinterRepair.Identification`** over Apache Kafka (KRaft mode), covering the **Happy Path**, **Business Rejection**, and **Poison Pill (`.dlq`)** handling:

```mermaid
sequenceDiagram
    participant Client as Service Desk / Technician
    participant Diag as PrinterRepair.Diagnostics<br/>(group: printerrepair-diagnostics-cg)
    participant DiagDb as DiagnosticsDb<br/>(diagnostics.*)
    participant Kafka as Apache Kafka (KRaft)<br/>diagnostics.repair-events.v1<br/>bah.invoice-events.v1
    participant Bah as PrinterRepair.BAH<br/>(group: printerrepair-bah-cg)
    participant BahDb as BahDb<br/>(bah.*)
    participant IdSvc as PrinterRepair.Identification<br/>(group: printerrepair-identification-cg)
    participant IdDb as IdentificationDb<br/>(identification.*)

    Client->>Diag: POST /api/v1/tickets/{ticketId}/completion<br/>(passedCalibrationTest: true)
    Diag->>DiagDb: SaveChangesAsync(): RepairTicket.Status = Completed
    DiagDb-->>Diag: Committed
    Diag->>Kafka: Produce to diagnostics.repair-events.v1<br/>Key = RepairTicketId | Event = RepairCompletedIntegrationEvent
    Kafka-->>Diag: ACK (acks = all)
    Diag-->>Client: HTTP 202 Accepted (returns immediately, no waiting for BAH/Identification)

    par Independent Consumer Groups Reading diagnostics.repair-events.v1
        alt Happy Path: Valid RepairCompletedIntegrationEvent
            Kafka->>Bah: Consume (Offset N, Partition P)
            Bah->>BahDb: Begin scope -> ServiceInvoice.Issue(...) -> SaveChangesAsync()
            BahDb-->>Bah: Committed
            Bah->>Kafka: Produce to bah.invoice-events.v1<br/>Key = RepairTicketId | Event = ServiceInvoiceIssuedIntegrationEvent
            Bah->>Kafka: _consumer.Commit(Offset N + 1) [EnableAutoCommit = false]
        and
            Kafka->>IdSvc: Consume (Offset N, Partition P)
            IdSvc->>IdDb: Begin scope -> Record printer repair history -> SaveChangesAsync()
            IdDb-->>IdSvc: Committed
            IdSvc->>Kafka: _consumer.Commit(Offset N + 1) [EnableAutoCommit = false]
        end
    and Business Rejection Path (Valid JSON, Domain Rule Violated — NOT sent to .dlq!)
        Kafka->>Bah: Consume RepairCompletedIntegrationEvent (e.g. invalid NIP or EUR)
        Bah->>Bah: DomainException (bah.invalid_tax_id / bah.invalid_currency)
        Bah->>Kafka: Produce to bah.invoice-events.v1<br/>Key = RepairTicketId | Event = InvoiceIssuanceRejectedIntegrationEvent
        Bah->>Kafka: _consumer.Commit(Offset N + 1)
    and Poison Pill Path (Malformed JSON / Schema Error — 0 Retries -> .dlq)
        Kafka->>Bah: Consume broken payload (JsonException / empty RepairTicketId)
        Bah->>Kafka: Produce unchanged raw bytes + diagnostic headers<br/>to diagnostics.repair-events.v1.dlq (acks = all)
        Kafka-->>Bah: DLQ Write ACK
        Bah->>Kafka: _consumer.Commit(Offset N + 1) [Partition unblocked!]
    end

    alt Downstream Reaction in Diagnostics (bah.invoice-events.v1)
        Kafka->>Diag: Consume ServiceInvoiceIssuedIntegrationEvent
        Diag->>DiagDb: Save billing reference (InvoiceId) -> SaveChangesAsync()
        Diag->>Kafka: _consumer.Commit(...)
    else Billing Rejection Compensation
        Kafka->>Diag: Consume InvoiceIssuanceRejectedIntegrationEvent
        Diag->>DiagDb: Flag RepairTicket for manual billing review -> SaveChangesAsync()
        Diag->>Kafka: _consumer.Commit(...)
    end
```

---

## 2. Service Integration Description & Topic Topology

### Step-by-Step Integration Flow
1. **Trigger (`PrinterRepair.Diagnostics`):** A technician finishes repairing a printer and calls `CompleteRepair` with a passing calibration test (`passedCalibrationTest: true`). `Diagnostics` transitions `RepairTicket` to `Completed`, saves it in `diagnostics.RepairTickets`, and publishes `RepairCompletedIntegrationEvent` to `diagnostics.repair-events.v1` using `RepairTicketId` as the Kafka Partition Key. The HTTP endpoint responds immediately without waiting for billing or history updates.
2. **Why Event-Driven Instead of Synchronous HTTP Chains:**
   - **Temporal Decoupling:** A slow database or temporary restart in `BAH` or `Identification` does not block workshop completion.
   - **Dependency Inversion (`FF-05`):** Future contexts (e.g. `Notifications` or `Analytics`) can subscribe to `diagnostics.repair-events.v1` with their own `group.id` and replay history from `Offset = 0` without modifying `PrinterRepair.Diagnostics`.
   - **Self-Contained Snapshots (No Callback Storms):** Events carry frozen business values (`totalAmount`, `currency`, `buyerTaxId`, `printerModel`, `diagnosticSummary`) so consumers never need to call `Diagnostics` back via `GET /api/v1/tickets/{id}`.
3. **Consumer Persistence & Manual Offset Commit (`EnableAutoCommit = false`):**
   - **`PrinterRepair.BAH` (`printerrepair-bah-cg`):** Opens a fresh DI scope, verifies idempotency for `RepairTicketId`, persists a new `ServiceInvoice` (`Status = Issued`) to `bah.ServiceInvoices`, publishes `ServiceInvoiceIssuedIntegrationEvent` to `bah.invoice-events.v1`, and calls `_consumer.Commit(result)` **only after** `SaveChangesAsync()` succeeds.
   - **`PrinterRepair.Identification` (`printerrepair-identification-cg`):** Opens a fresh DI scope, logs the completed repair snapshot against `ClientAccountId` / `RegisteredPrinterId` in `identification.*`, and calls `_consumer.Commit(result)` after `SaveChangesAsync()`.
   - **`PrinterRepair.Diagnostics` (`printerrepair-diagnostics-cg`):** Listens to `bah.invoice-events.v1`; stores the `InvoiceId` link on `ServiceInvoiceIssuedIntegrationEvent` or flags the ticket for billing review on `InvoiceIssuanceRejectedIntegrationEvent`, then calls `_consumer.Commit(result)`.
4. **Durability & Retention Policy Choice:**
   - **Fact Streams (`delete`):** `diagnostics.repair-events.v1` and `bah.invoice-events.v1` preserve full chronological audit history with `acks = all`, `enable.idempotence = true` (`RF = 3`, `min.insync.replicas = 2`, `unclean.leader.election.enable = false` in Production; `RF = 1` in local Docker Compose KRaft).
   - **Reference State Stream (`compact`):** `identification.client-snapshots.v1` retains the latest `ClientAccount` snapshot (including normalized `TaxId` and billing status) per `ClientAccountId` regardless of age, and emits a **Tombstone** (`Key = ClientAccountId`, `Value = null`) when a client account is removed.

### Compact Topic Topology Table

| Topic | Producer | Partitions (Dev / Prod) | Partition Key | Durability (Prod) | Retention Policy | Consumer Groups (`group.id`) | `.dlq` Topic & Error Handling |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| `diagnostics.repair-events.v1` | `PrinterRepair.Diagnostics` | `3 / 12` | `RepairTicketId` (`Guid`) | `acks=all`, `RF=3`, `min.ISR=2` | `delete` (14 days) | `printerrepair-bah-cg`, `printerrepair-identification-cg` | `diagnostics.repair-events.v1.dlq` (`delete`, 30 days) — 0 retries for broken JSON/schema; `acks=all` before main offset commit |
| `bah.invoice-events.v1` | `PrinterRepair.BAH` | `3 / 12` | `RepairTicketId` (`Guid`) | `acks=all`, `RF=3`, `min.ISR=2` | `delete` (30 days) | `printerrepair-diagnostics-cg` | `bah.invoice-events.v1.dlq` (`delete`, 30 days) — business rejections emit `InvoiceIssuanceRejectedIntegrationEvent` on main topic, never `.dlq` |
| `identification.client-snapshots.v1` | `PrinterRepair.Identification` | `3 / 6` | `ClientAccountId` (`Guid`) | `acks=all`, `RF=3`, `min.ISR=2` | `compact` (`delete.retention.ms = 24h`) | `printerrepair-diagnostics-cache-cg`, `printerrepair-bah-cache-cg` | `identification.client-snapshots.v1.dlq` (`delete`, 30 days) — deletions emit Tombstone (`Value = null`) |

---

## 3. Complete AI-Ready Data, Event & Rule Model

> **Isolation Rule (`FF-05`):** Each microservice defines its own local `internal sealed record` (or `.Application` contract) matching these exact property names and JSON schema. Never create a shared `.Contracts` project or `<ProjectReference>` between `Diagnostics`, `BAH`, and `Identification`.

### 3.1 C# Integration Event Contracts

```csharp
namespace PrinterRepair.IntegrationContracts;

// 1. Success Event — Published to: diagnostics.repair-events.v1 (Key = RepairTicketId)
public sealed record RepairCompletedIntegrationEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredOnUtc,
    string CorrelationId,
    Guid PartitionKey,
    Guid RepairTicketId,
    Guid ClientId,
    string BuyerTaxId,
    string PrinterModel,
    decimal FinalRepairCost,
    string Currency,
    string? DiagnosticSummary);

// 2. Success Event — Published to: bah.invoice-events.v1 (Key = RepairTicketId)
public sealed record ServiceInvoiceIssuedIntegrationEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredOnUtc,
    string CorrelationId,
    Guid PartitionKey,
    Guid InvoiceId,
    Guid RepairTicketId,
    Guid ClientId,
    string BuyerTaxId,
    decimal TotalAmount,
    string Currency,
    DateTimeOffset IssuedAtUtc);

// 3. Success Event — Published to: bah.invoice-events.v1 (Key = RepairTicketId)
public sealed record HardwareHandedOverIntegrationEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredOnUtc,
    string CorrelationId,
    Guid PartitionKey,
    Guid InvoiceId,
    Guid RepairTicketId,
    Guid ClientId,
    Guid ReleasedByStaffId,
    string PickupRecipientName,
    DateTimeOffset HandedOverAtUtc);

// 4. Business Failure Event — Published to: bah.invoice-events.v1 (Key = RepairTicketId)
public sealed record InvoiceIssuanceRejectedIntegrationEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredOnUtc,
    string CorrelationId,
    Guid PartitionKey,
    Guid RepairTicketId,
    Guid ClientId,
    string ErrorCode,
    string Reason);
```

### 3.2 Sample JSON Payloads (Self-Contained Snapshots)

#### Event 1: `RepairCompletedIntegrationEvent` (`diagnostics.repair-events.v1`)
```json
{
  "eventId": "01939b4e-7c12-7a40-9f11-82c41e0091a2",
  "eventType": "printerrepair.diagnostics.repair-completed.v1",
  "occurredOnUtc": "2026-12-18T16:10:04.120Z",
  "correlationId": "corr-7c9e6679-01",
  "partitionKey": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
  "repairTicketId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
  "clientId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "buyerTaxId": "5252344078",
  "printerModel": "HP LaserJet Pro M404dn",
  "finalRepairCost": 450.00,
  "currency": "PLN",
  "diagnosticSummary": "Replaced fuser assembly and passed calibration test."
}
```

#### Event 2: `ServiceInvoiceIssuedIntegrationEvent` (`bah.invoice-events.v1`)
```json
{
  "eventId": "01939b4f-1022-7b11-8a42-9910ab45cd01",
  "eventType": "printerrepair.bah.invoice-issued.v1",
  "occurredOnUtc": "2026-12-18T16:10:04.245Z",
  "correlationId": "corr-7c9e6679-01",
  "partitionKey": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
  "invoiceId": "a1b2c3d4-e5f6-7890-abcd-ef1234567890",
  "repairTicketId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
  "clientId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "buyerTaxId": "5252344078",
  "totalAmount": 450.00,
  "currency": "PLN",
  "issuedAtUtc": "2026-12-18T16:10:04.230Z"
}
```

#### Event 3: `HardwareHandedOverIntegrationEvent` (`bah.invoice-events.v1`)
```json
{
  "eventId": "01939b52-88a1-7c90-b410-3301ef98ab77",
  "eventType": "printerrepair.bah.hardware-handed-over.v1",
  "occurredOnUtc": "2026-12-18T16:35:00.110Z",
  "correlationId": "corr-a1b2c3d4-03",
  "partitionKey": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
  "invoiceId": "a1b2c3d4-e5f6-7890-abcd-ef1234567890",
  "repairTicketId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
  "clientId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "releasedByStaffId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "pickupRecipientName": "Jan Kowalski",
  "handedOverAtUtc": "2026-12-18T16:35:00.000Z"
}
```

#### Event 4: `InvoiceIssuanceRejectedIntegrationEvent` (`bah.invoice-events.v1` — Business Failure)
```json
{
  "eventId": "01939b50-44d0-7e12-9012-7721cc89de10",
  "eventType": "printerrepair.bah.invoice-issuance-rejected.v1",
  "occurredOnUtc": "2026-12-18T16:10:04.260Z",
  "correlationId": "corr-7c9e6679-02",
  "partitionKey": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
  "repairTicketId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
  "clientId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "errorCode": "bah.invalid_tax_id",
  "reason": "Tax identifier '1234567890' is not a valid 10-digit Polish NIP."
}
```

#### Dead Letter Message Envelope (`diagnostics.repair-events.v1.dlq`)
```json
{
  "topic": "diagnostics.repair-events.v1.dlq",
  "key": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
  "headers": {
    "x-original-topic": "diagnostics.repair-events.v1",
    "x-original-partition": "1",
    "x-original-offset": "425",
    "x-consumer-group": "printerrepair-bah-cg",
    "x-exception-type": "System.Text.Json.JsonException",
    "x-exception-message": "The JSON value could not be converted to System.Decimal. Path: $.finalRepairCost",
    "x-failed-at-utc": "2026-12-18T16:11:02.402Z",
    "correlation-id": "corr-7c9e6679-99"
  },
  "value": "{\"eventId\":\"01939b51-0001\",\"repairTicketId\":\"7c9e6679-7425-40de-944b-e07fc1f90ae7\",\"finalRepairCost\":\"INVALID\"}"
}
```

### 3.3 Implementation Rules for the AI Agent

1. **Deterministic Partition Key (`Message.Key`):** Always set `Message.Key` to the aggregate identifier (`RepairTicketId.ToString()` for repair/invoice streams, `ClientAccountId.ToString()` for client snapshots). Never publish with `Key = null` or a random `EventId`.
2. **Manual Offset Commit (`EnableAutoCommit = false`):** Always configure `EnableAutoCommit = false` and `EnableAutoOffsetStore = false` on Kafka consumers, and invoke `_consumer.Commit(result)` strictly **after** `await _dbContext.SaveChangesAsync(ct)` succeeds.
3. **Fresh DI Scope Per Message:** Inside every `BackgroundService` consumer loop, create a fresh scope per message (`await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope()`) before resolving scoped repositories or `DbContext` instances.
4. **Poison Pill `.dlq` vs. Business Failures & Outbox Readiness:** Route deserialization/schema errors immediately (0 retries) with diagnostic headers to `<topic>.dlq` (`acks = all`) before committing the main topic offset; publish domain rejections as explicit failure events (never to `.dlq`). Once Transactional Outbox (`OutboxMessages`) is introduced, CQRS handlers must never call `ProduceAsync` directly.
