using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using PrinterRepair.BAH.Application.Abstractions;
using PrinterRepair.BAH.Application.Abstractions.Messaging;
using PrinterRepair.BAH.Application.DTOs;
using PrinterRepair.BAH.Application.Exceptions;
using PrinterRepair.BAH.Application.Features.Invoices.Commands;
using PrinterRepair.BAH.Application.Features.Invoices.Queries;
using PrinterRepair.BAH.Domain.Exceptions;
using PrinterRepair.BAH.Presentation.Contracts;

namespace PrinterRepair.BAH.Presentation.Controllers;

[ApiController]
[Route("api/v1/invoices")]
public sealed class InvoicesController : ControllerBase
{
    private static readonly JsonSerializerOptions IdempotencyJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ICommandHandler<IssueInvoiceCommand, ServiceInvoiceSnapshot> _issueHandler;
    private readonly IQueryHandler<GetInvoiceByIdQuery, ServiceInvoiceSnapshot> _getByIdHandler;
    private readonly ICommandHandler<RecordInvoicePaymentCommand, PaymentConfirmationSnapshot> _paymentHandler;
    private readonly ICommandHandler<ConfirmHardwareHandoverCommand, ServiceInvoiceSnapshot> _handoverHandler;
    private readonly IIdempotencyStore _idempotencyStore;

    public InvoicesController(
        ICommandHandler<IssueInvoiceCommand, ServiceInvoiceSnapshot> issueHandler,
        IQueryHandler<GetInvoiceByIdQuery, ServiceInvoiceSnapshot> getByIdHandler,
        ICommandHandler<RecordInvoicePaymentCommand, PaymentConfirmationSnapshot> paymentHandler,
        ICommandHandler<ConfirmHardwareHandoverCommand, ServiceInvoiceSnapshot> handoverHandler,
        IIdempotencyStore idempotencyStore)
    {
        _issueHandler = issueHandler;
        _getByIdHandler = getByIdHandler;
        _paymentHandler = paymentHandler;
        _handoverHandler = handoverHandler;
        _idempotencyStore = idempotencyStore;
    }

    [HttpPost(Name = "issueInvoice")]
    [ProducesResponseType<ServiceInvoiceDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> IssueInvoice(
        [FromHeader(Name = "Idempotency-Key")] Guid? idempotencyKey,
        [FromBody] IssueInvoiceRequest request,
        CancellationToken ct)
    {
        if (idempotencyKey is null || idempotencyKey == Guid.Empty)
        {
            return CreateProblem(
                StatusCodes.Status400BadRequest,
                "Missing Idempotency-Key",
                "Header 'Idempotency-Key' with a valid non-empty UUID is required.",
                "validation.contract_violation");
        }

        const string path = "/api/v1/invoices";
        string payloadHash = ComputePayloadHash(request);

        StoredIdempotentResponse? existing = await _idempotencyStore.FindAsync(idempotencyKey.Value, path, ct);
        if (existing is not null)
        {
            if (!string.Equals(existing.RequestPayloadHash, payloadHash, StringComparison.Ordinal))
            {
                var conflict = new IdempotencyConflictException(idempotencyKey.Value);
                return CreateProblem(StatusCodes.Status409Conflict, "Idempotency Key Conflict", conflict.Message, conflict.Code);
            }

            Response.Headers["Idempotent-Replayed"] = "true";
            ServiceInvoiceDto replayed = JsonSerializer.Deserialize<ServiceInvoiceDto>(
                existing.ResponseBodyJson,
                IdempotencyJsonOptions)!;
            return StatusCode(existing.StatusCode, replayed);
        }

        try
        {
            ServiceInvoiceSnapshot snapshot = await _issueHandler.HandleAsync(
                new IssueInvoiceCommand(
                    request.RepairTicketId,
                    request.ClientId,
                    request.BuyerTaxId,
                    request.PrinterModel,
                    request.TotalAmount,
                    request.Currency,
                    request.DiagnosticSummary),
                ct);

            ServiceInvoiceDto dto = ToInvoiceDto(snapshot);
            string serialized = JsonSerializer.Serialize(dto, IdempotencyJsonOptions);
            await _idempotencyStore.SaveAsync(
                idempotencyKey.Value,
                path,
                payloadHash,
                StatusCodes.Status201Created,
                serialized,
                ct);

            return CreatedAtAction(nameof(GetInvoiceById), new { invoiceId = dto.InvoiceId }, dto);
        }
        catch (InvoiceAlreadyExistsException ex)
        {
            return CreateProblem(StatusCodes.Status409Conflict, "Invoice Already Exists", ex.Message, ex.Code);
        }
        catch (DomainException ex)
        {
            return CreateProblem(StatusCodes.Status422UnprocessableEntity, "Business Rule Violation", ex.Message, ex.Code);
        }
    }

    [HttpGet("{invoiceId:guid}", Name = "getInvoiceById")]
    [ProducesResponseType<ServiceInvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetInvoiceById([FromRoute] Guid invoiceId, CancellationToken ct)
    {
        try
        {
            ServiceInvoiceSnapshot snapshot = await _getByIdHandler.HandleAsync(new GetInvoiceByIdQuery(invoiceId), ct);
            return Ok(ToInvoiceDto(snapshot));
        }
        catch (InvoiceNotFoundException ex)
        {
            return CreateProblem(StatusCodes.Status404NotFound, "Invoice Not Found", ex.Message, ex.Code);
        }
    }

    [HttpPost("{invoiceId:guid}/payments", Name = "recordInvoicePayment")]
    [ProducesResponseType<PaymentConfirmationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> RecordInvoicePayment(
        [FromRoute] Guid invoiceId,
        [FromHeader(Name = "Idempotency-Key")] Guid? idempotencyKey,
        [FromBody] RecordInvoicePaymentRequest request,
        CancellationToken ct)
    {
        if (idempotencyKey is null || idempotencyKey == Guid.Empty)
        {
            return CreateProblem(
                StatusCodes.Status400BadRequest,
                "Missing Idempotency-Key",
                "Header 'Idempotency-Key' with a valid non-empty UUID is required.",
                "validation.contract_violation");
        }

        string path = $"/api/v1/invoices/{invoiceId}/payments";
        string payloadHash = ComputePayloadHash(request);

        StoredIdempotentResponse? existing = await _idempotencyStore.FindAsync(idempotencyKey.Value, path, ct);
        if (existing is not null)
        {
            if (!string.Equals(existing.RequestPayloadHash, payloadHash, StringComparison.Ordinal))
            {
                var conflict = new IdempotencyConflictException(idempotencyKey.Value);
                return CreateProblem(StatusCodes.Status409Conflict, "Idempotency Key Conflict", conflict.Message, conflict.Code);
            }

            Response.Headers["Idempotent-Replayed"] = "true";
            PaymentConfirmationDto replayed = JsonSerializer.Deserialize<PaymentConfirmationDto>(
                existing.ResponseBodyJson,
                IdempotencyJsonOptions)!;
            return StatusCode(existing.StatusCode, replayed);
        }

        try
        {
            PaymentConfirmationSnapshot snapshot = await _paymentHandler.HandleAsync(
                new RecordInvoicePaymentCommand(
                    invoiceId,
                    request.Amount,
                    request.Currency,
                    request.PaymentMethodToken),
                ct);

            var dto = new PaymentConfirmationDto(
                snapshot.PaymentId,
                snapshot.InvoiceId,
                snapshot.Authorized,
                snapshot.Status,
                snapshot.GatewayReference,
                snapshot.FailureCode,
                snapshot.ProcessedAtUtc);

            string serialized = JsonSerializer.Serialize(dto, IdempotencyJsonOptions);
            await _idempotencyStore.SaveAsync(
                idempotencyKey.Value,
                path,
                payloadHash,
                StatusCodes.Status200OK,
                serialized,
                ct);

            return Ok(dto);
        }
        catch (InvoiceNotFoundException ex)
        {
            return CreateProblem(StatusCodes.Status404NotFound, "Invoice Not Found", ex.Message, ex.Code);
        }
        catch (DomainException ex)
        {
            return CreateProblem(StatusCodes.Status422UnprocessableEntity, "Business Rule Violation", ex.Message, ex.Code);
        }
    }

    [HttpPost("{invoiceId:guid}/handovers", Name = "confirmHardwareHandover")]
    [ProducesResponseType<ServiceInvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ConfirmHardwareHandover(
        [FromRoute] Guid invoiceId,
        [FromHeader(Name = "Idempotency-Key")] Guid? idempotencyKey,
        [FromBody] ConfirmHardwareHandoverRequest request,
        CancellationToken ct)
    {
        if (idempotencyKey is null || idempotencyKey == Guid.Empty)
        {
            return CreateProblem(
                StatusCodes.Status400BadRequest,
                "Missing Idempotency-Key",
                "Header 'Idempotency-Key' with a valid non-empty UUID is required.",
                "validation.contract_violation");
        }

        string path = $"/api/v1/invoices/{invoiceId}/handovers";
        string payloadHash = ComputePayloadHash(request);

        StoredIdempotentResponse? existing = await _idempotencyStore.FindAsync(idempotencyKey.Value, path, ct);
        if (existing is not null)
        {
            if (!string.Equals(existing.RequestPayloadHash, payloadHash, StringComparison.Ordinal))
            {
                var conflict = new IdempotencyConflictException(idempotencyKey.Value);
                return CreateProblem(StatusCodes.Status409Conflict, "Idempotency Key Conflict", conflict.Message, conflict.Code);
            }

            Response.Headers["Idempotent-Replayed"] = "true";
            ServiceInvoiceDto replayed = JsonSerializer.Deserialize<ServiceInvoiceDto>(
                existing.ResponseBodyJson,
                IdempotencyJsonOptions)!;
            return StatusCode(existing.StatusCode, replayed);
        }

        try
        {
            ServiceInvoiceSnapshot snapshot = await _handoverHandler.HandleAsync(
                new ConfirmHardwareHandoverCommand(
                    invoiceId,
                    request.ReleasedByStaffId,
                    request.PickupRecipientName,
                    request.HandoverNotes),
                ct);

            ServiceInvoiceDto dto = ToInvoiceDto(snapshot);
            string serialized = JsonSerializer.Serialize(dto, IdempotencyJsonOptions);
            await _idempotencyStore.SaveAsync(
                idempotencyKey.Value,
                path,
                payloadHash,
                StatusCodes.Status200OK,
                serialized,
                ct);

            return Ok(dto);
        }
        catch (InvoiceNotFoundException ex)
        {
            return CreateProblem(StatusCodes.Status404NotFound, "Invoice Not Found", ex.Message, ex.Code);
        }
        catch (DomainException ex)
        {
            return CreateProblem(StatusCodes.Status422UnprocessableEntity, "Business Rule Violation", ex.Message, ex.Code);
        }
    }

    private ObjectResult CreateProblem(int statusCode, string title, string detail, string errorCode)
    {
        var problem = new ProblemDetails
        {
            Type = $"https://printerrepair.local/errors/{errorCode}",
            Title = title,
            Status = statusCode,
            Detail = detail,
            Instance = HttpContext.Request.Path
        };
        problem.Extensions["errorCode"] = errorCode;

        return new ObjectResult(problem)
        {
            StatusCode = statusCode,
            ContentTypes = { "application/problem+json" }
        };
    }

    private static ServiceInvoiceDto ToInvoiceDto(ServiceInvoiceSnapshot s) =>
        new(
            s.InvoiceId,
            s.RepairTicketId,
            s.ClientId,
            s.BuyerTaxId,
            s.TotalAmount,
            s.StorageFeeAmount,
            s.Currency,
            s.Status,
            s.IsPaid,
            s.IssuedAtUtc,
            s.PaidAtUtc,
            s.HandedOverAtUtc);

    private static string ComputePayloadHash<T>(T payload)
    {
        string canonicalJson = JsonSerializer.Serialize(payload, IdempotencyJsonOptions);
        byte[] hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonicalJson));
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }
}
