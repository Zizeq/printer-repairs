using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using PrinterRepair.BAH.IntegrationTests.Infrastructure;

namespace PrinterRepair.BAH.IntegrationTests.Endpoints;

[Collection(BahIntegrationCollection.Name)]
public sealed class InvoicesEndpointsIntegrationTests
{
    private readonly BahContainerFactory _factory;
    private readonly HttpClient _client;

    public InvoicesEndpointsIntegrationTests(BahContainerFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task IssueAndGetInvoice_WithValidOpenApiContract_PersistsInSqlContainerAndSerializesStringEnum()
    {
        // Arrange
        var repairTicketId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var idempotencyKey = Guid.NewGuid();

        var body = new
        {
            repairTicketId,
            clientId,
            buyerTaxId = "5252344078",
            printerModel = "HP LaserJet Pro M404dn",
            totalAmount = 450.00m,
            currency = "PLN",
            diagnosticSummary = "Replaced fuser assembly and passed calibration test."
        };

        // Act 1 – issue invoice through full HTTP -> CQRS -> EF Core -> MSSQL container pipeline
        HttpResponseMessage postResponse = await SendPostAsync("/api/v1/invoices", idempotencyKey, body);

        // Assert 1 – 201 Created and raw JSON contract compliance (string enum "Issued")
        Assert.Equal(HttpStatusCode.Created, postResponse.StatusCode);

        using JsonDocument postJson = JsonDocument.Parse(await postResponse.Content.ReadAsStringAsync());
        JsonElement root = postJson.RootElement;

        Guid createdInvoiceId = root.GetProperty("invoiceId").GetGuid();
        Assert.NotEqual(Guid.Empty, createdInvoiceId);
        Assert.Equal(repairTicketId, root.GetProperty("repairTicketId").GetGuid());
        Assert.Equal(clientId, root.GetProperty("clientId").GetGuid());
        Assert.Equal("5252344078", root.GetProperty("buyerTaxId").GetString());
        Assert.Equal(450.00m, root.GetProperty("totalAmount").GetDecimal());
        Assert.Equal("PLN", root.GetProperty("currency").GetString());
        Assert.False(root.GetProperty("isPaid").GetBoolean());
        Assert.Equal(JsonValueKind.String, root.GetProperty("status").ValueKind);
        Assert.Equal("Issued", root.GetProperty("status").GetString());

        // Act 2 – read persisted invoice back from SQL Server container
        HttpResponseMessage getResponse = await _client.GetAsync($"/api/v1/invoices/{createdInvoiceId}");

        // Assert 2
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        using JsonDocument getJson = JsonDocument.Parse(await getResponse.Content.ReadAsStringAsync());
        Assert.Equal(createdInvoiceId, getJson.RootElement.GetProperty("invoiceId").GetGuid());
        Assert.Equal(450.00m, getJson.RootElement.GetProperty("totalAmount").GetDecimal());
        Assert.Equal("Issued", getJson.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task IssueInvoice_SameIdempotencyKey_ReplaysIdenticalPayloadAndBlocksModifiedPayloadWith409ProblemDetails()
    {
        // Arrange
        var repairTicketId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var sharedIdempotencyKey = Guid.NewGuid();

        var originalBody = new
        {
            repairTicketId,
            clientId,
            buyerTaxId = "5252344078",
            printerModel = "HP LaserJet Pro M404dn",
            totalAmount = 320.00m,
            currency = "PLN",
            diagnosticSummary = "Cleaned paper feed rollers."
        };

        // Act 1 – initial call stores invoice + idempotency record
        HttpResponseMessage firstResponse = await SendPostAsync("/api/v1/invoices", sharedIdempotencyKey, originalBody);
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        using JsonDocument firstDoc = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync());
        Guid firstInvoiceId = firstDoc.RootElement.GetProperty("invoiceId").GetGuid();

        // Act 2 – safe replay with identical payload
        HttpResponseMessage replayResponse = await SendPostAsync("/api/v1/invoices", sharedIdempotencyKey, originalBody);

        // Assert 2
        Assert.Equal(HttpStatusCode.Created, replayResponse.StatusCode);
        Assert.True(replayResponse.Headers.Contains("Idempotent-Replayed"));
        using JsonDocument replayDoc = JsonDocument.Parse(await replayResponse.Content.ReadAsStringAsync());
        Assert.Equal(firstInvoiceId, replayDoc.RootElement.GetProperty("invoiceId").GetGuid());

        // Act 3 – tamper with totalAmount under the same Idempotency-Key
        var tamperedBody = new
        {
            repairTicketId,
            clientId,
            buyerTaxId = "5252344078",
            printerModel = "HP LaserJet Pro M404dn",
            totalAmount = 999.00m,
            currency = "PLN",
            diagnosticSummary = "Cleaned paper feed rollers."
        };

        HttpResponseMessage conflictResponse = await SendPostAsync("/api/v1/invoices", sharedIdempotencyKey, tamperedBody);

        // Assert 3 – 409 Conflict with RFC 9457 application/problem+json and errorCode
        Assert.Equal(HttpStatusCode.Conflict, conflictResponse.StatusCode);
        Assert.Equal("application/problem+json", conflictResponse.Content.Headers.ContentType?.MediaType);

        ProblemDetails? problem = await conflictResponse.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(409, problem.Status);
        Assert.True(problem.Extensions.ContainsKey("errorCode"));
        Assert.Equal("idempotency.payload_mismatch", problem.Extensions["errorCode"]?.ToString());
    }

    [Fact]
    public async Task RecordPaymentAndConfirmHandover_EnforcesUnpaidInvariantAndPersistsTransitions()
    {
        // Arrange – issue unpaid invoice
        var issueResponse = await SendPostAsync("/api/v1/invoices", Guid.NewGuid(), new
        {
            repairTicketId = Guid.NewGuid(),
            clientId = Guid.NewGuid(),
            buyerTaxId = "5252344078",
            printerModel = "Brother HL-L2350DW",
            totalAmount = 250.00m,
            currency = "PLN",
            diagnosticSummary = "Replaced drum unit."
        });
        Assert.Equal(HttpStatusCode.Created, issueResponse.StatusCode);
        using JsonDocument issuedDoc = JsonDocument.Parse(await issueResponse.Content.ReadAsStringAsync());
        Guid invoiceId = issuedDoc.RootElement.GetProperty("invoiceId").GetGuid();

        var handoverBody = new
        {
            releasedByStaffId = Guid.NewGuid(),
            pickupRecipientName = "Jan Kowalski",
            handoverNotes = "Verified client ID."
        };

        // Act 1 – attempt handover before payment (must fail with 422 ProblemDetails)
        HttpResponseMessage unpaidHandoverResponse = await SendPostAsync(
            $"/api/v1/invoices/{invoiceId}/handovers",
            Guid.NewGuid(),
            handoverBody);

        // Assert 1
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unpaidHandoverResponse.StatusCode);
        Assert.Equal("application/problem+json", unpaidHandoverResponse.Content.Headers.ContentType?.MediaType);
        ProblemDetails? handoverProblem = await unpaidHandoverResponse.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(handoverProblem);
        Assert.Equal("bah.invoice_unpaid_handover_forbidden", handoverProblem.Extensions["errorCode"]?.ToString());

        // Act 2 – record payment
        HttpResponseMessage payResponse = await SendPostAsync(
            $"/api/v1/invoices/{invoiceId}/payments",
            Guid.NewGuid(),
            new
            {
                amount = 250.00m,
                currency = "PLN",
                paymentMethodToken = "tok_visa_printerrepair_8841"
            });

        // Assert 2
        Assert.Equal(HttpStatusCode.OK, payResponse.StatusCode);
        using JsonDocument payDoc = JsonDocument.Parse(await payResponse.Content.ReadAsStringAsync());
        Assert.True(payDoc.RootElement.GetProperty("authorized").GetBoolean());
        Assert.Equal("Paid", payDoc.RootElement.GetProperty("status").GetString());

        // Act 3 – confirm hardware handover after payment
        HttpResponseMessage paidHandoverResponse = await SendPostAsync(
            $"/api/v1/invoices/{invoiceId}/handovers",
            Guid.NewGuid(),
            handoverBody);

        // Assert 3
        Assert.Equal(HttpStatusCode.OK, paidHandoverResponse.StatusCode);
        using JsonDocument handoverDoc = JsonDocument.Parse(await paidHandoverResponse.Content.ReadAsStringAsync());
        Assert.Equal("HandedOver", handoverDoc.RootElement.GetProperty("status").GetString());
        Assert.True(handoverDoc.RootElement.GetProperty("isPaid").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, handoverDoc.RootElement.GetProperty("handedOverAtUtc").ValueKind);
    }

    [Fact]
    public async Task DistributedCache_ConfiguredAgainstRedisContainer_StoresAndRetrievesValuesOverTcp()
    {
        // Arrange
        await using AsyncServiceScope scope = _factory.Services.CreateAsyncScope();
        IDistributedCache cache = scope.ServiceProvider.GetRequiredService<IDistributedCache>();

        string cacheKey = $"invoice-status:{Guid.NewGuid()}";
        const string expectedPayload = "{\"status\":\"Paid\",\"currency\":\"PLN\"}";

        // Act
        await cache.SetStringAsync(cacheKey, expectedPayload, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
        });
        string? cachedValue = await cache.GetStringAsync(cacheKey);

        // Assert
        Assert.Equal(expectedPayload, cachedValue);
    }

    private async Task<HttpResponseMessage> SendPostAsync(string url, Guid idempotencyKey, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("Idempotency-Key", idempotencyKey.ToString());
        request.Content = JsonContent.Create(body);
        return await _client.SendAsync(request);
    }
}
