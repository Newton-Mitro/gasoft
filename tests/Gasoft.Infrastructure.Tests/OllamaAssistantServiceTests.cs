using System.Net;
using System.Text;
using System.Text.Json;
using Gasoft.Application.Abstractions;
using Gasoft.Application.Assistant;
using Gasoft.Application.Reports;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Assistant;
using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Gasoft.Infrastructure.Tests;

public sealed class OllamaAssistantServiceTests
{
    [Fact]
    public async Task ReplyAsync_uses_read_only_report_tool_and_returns_source()
    {
        var handler = new QueueHandler(
            """{"message":{"role":"assistant","tool_calls":[{"function":{"name":"get_cash_flow","arguments":{"fromDate":"2026-01-01","toDate":"2026-01-31"}}}]}}""",
            """{"message":{"role":"assistant","content":"Cash increased by 42 USD during the period."}}""");
        await using var db = CreateDbContext();
        await SeedCompanyAsync(db, tenantId: 12, companyId: 77);
        var reports = new ReportingServiceStub();
        var service = CreateService(handler, db, reports);

        var result = await service.ReplyAsync(
            12,
            77,
            [new AssistantMessage("user", "How did cash change in January?")],
            CancellationToken.None);

        Assert.Equal("Cash increased by 42 USD during the period.", result.Content);
        var source = Assert.Single(result.Sources);
        Assert.Equal("Cash flow", source.Title);
        Assert.Equal("/reports/cash-flow", source.Path);
        Assert.Equal("2026-01-01 to 2026-01-31", source.Period);
        Assert.Equal("2026-01-01", source.QueryParams["fromDate"]);
        Assert.Equal("2026-01-31", source.QueryParams["toDate"]);
        Assert.Equal((77L, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)), reports.CashFlowRequest);
        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Equal("http://localhost:11434/api/chat", handler.RequestUris[0]);
        Assert.Null(handler.ApiKeys[0]);
        using var request = JsonDocument.Parse(handler.RequestBodies[0]);
        Assert.Equal("qwen2.5:3b", request.RootElement.GetProperty("model").GetString());
        var messages = request.RootElement.GetProperty("messages");
        var systemInstruction = messages[0].GetProperty("content").GetString();
        Assert.Contains("Respond warmly and briefly to greetings", systemInstruction, StringComparison.Ordinal);
        Assert.Contains("answer directly without a report lookup", systemInstruction, StringComparison.Ordinal);
        var toolNames = request.RootElement.GetProperty("tools").EnumerateArray()
            .Select(tool => tool.GetProperty("function").GetProperty("name").GetString() ?? string.Empty)
            .ToArray();
        Assert.Equal(
            ["get_cash_flow", "get_trial_balance", "get_income_statement", "get_balance_sheet", "get_receivables_aging"],
            toolNames);
        Assert.Contains("\"role\":\"tool\"", handler.RequestBodies[1], StringComparison.Ordinal);
        Assert.DoesNotContain("private-bank-account", handler.RequestBodies[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplyAsync_responds_to_greetings_without_a_report_lookup()
    {
        var handler = new QueueHandler();
        await using var db = CreateDbContext();
        await SeedCompanyAsync(db, tenantId: 12, companyId: 77);
        var service = CreateService(handler, db, new ReportingServiceStub());

        var result = await service.ReplyAsync(
            12,
            77,
            [new AssistantMessage("user", "Hi")],
            CancellationToken.None);

        Assert.Contains("Hi!", result.Content, StringComparison.Ordinal);
        Assert.Empty(result.Sources);
        Assert.Empty(handler.RequestBodies);
    }

    [Theory]
    [InlineData("Good morning", "Good morning!")]
    [InlineData("Good afternoon", "Good afternoon!")]
    [InlineData("Good evening!", "Good evening!")]
    public async Task ReplyAsync_responds_to_time_of_day_greetings_without_a_provider_call(
        string greeting,
        string expectedReply)
    {
        var handler = new QueueHandler();
        await using var db = CreateDbContext();
        await SeedCompanyAsync(db, tenantId: 12, companyId: 77);
        var service = CreateService(handler, db, new ReportingServiceStub());

        var result = await service.ReplyAsync(
            12,
            77,
            [new AssistantMessage("user", greeting)],
            CancellationToken.None);

        Assert.StartsWith(expectedReply, result.Content, StringComparison.Ordinal);
        Assert.Empty(handler.RequestBodies);
    }

    [Fact]
    public async Task ReplyAsync_lists_supported_capabilities_without_a_report_lookup()
    {
        var handler = new QueueHandler();
        await using var db = CreateDbContext();
        await SeedCompanyAsync(db, tenantId: 12, companyId: 77);
        var service = CreateService(handler, db, new ReportingServiceStub());

        var result = await service.ReplyAsync(
            12,
            77,
            [new AssistantMessage("user", "What can you do?")],
            CancellationToken.None);

        Assert.Contains("cash flow", result.Content, StringComparison.Ordinal);
        Assert.Contains("balance sheets", result.Content, StringComparison.Ordinal);
        Assert.Empty(result.Sources);
        Assert.Empty(handler.RequestBodies);
    }

    [Fact]
    public async Task ReplyAsync_rejects_a_company_from_another_tenant_before_calling_provider()
    {
        var handler = new QueueHandler();
        await using var db = CreateDbContext();
        await SeedCompanyAsync(db, tenantId: 12, companyId: 77);
        var service = CreateService(handler, db, new ReportingServiceStub());

        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.ReplyAsync(
            99,
            77,
            [new AssistantMessage("user", "Show my cash flow.")],
            CancellationToken.None));

        Assert.Empty(handler.RequestBodies);
    }

    [Fact]
    public async Task ReplyAsync_returns_a_provider_error_without_exposing_provider_response_body()
    {
        var responseBody = """{"error":{"code":503,"message":"private provider diagnostic","status":"UNAVAILABLE"}}""";
        var handler = new QueueHandler(responseBody, responseBody, responseBody)
        {
            ResponseStatuses =
            [
                HttpStatusCode.ServiceUnavailable,
                HttpStatusCode.ServiceUnavailable,
                HttpStatusCode.ServiceUnavailable
            ]
        };
        await using var db = CreateDbContext();
        await SeedCompanyAsync(db, tenantId: 12, companyId: 77);
        var service = CreateService(handler, db, new ReportingServiceStub());

        var exception = await Assert.ThrowsAsync<AssistantProviderException>(() => service.ReplyAsync(
            12,
            77,
            [new AssistantMessage("user", "Summarize cash flow.")],
            CancellationToken.None));

        Assert.DoesNotContain("private provider diagnostic", exception.Message, StringComparison.Ordinal);
        Assert.Equal((int)HttpStatusCode.ServiceUnavailable, exception.ProviderStatusCode);
        Assert.Equal("UNAVAILABLE", exception.ProviderErrorCode);
        Assert.Equal(3, handler.RequestBodies.Count);
    }

    [Fact]
    public async Task ReplyAsync_retries_transient_provider_errors_until_success()
    {
        var handler = new QueueHandler(
            """{"error":{"code":503,"message":"temporarily unavailable","status":"UNAVAILABLE"}}""",
            """{"error":{"code":503,"message":"temporarily unavailable","status":"UNAVAILABLE"}}""",
            """{"message":{"role":"assistant","content":"Try again succeeded."}}""")
        {
            ResponseStatuses =
            [
                HttpStatusCode.ServiceUnavailable,
                HttpStatusCode.ServiceUnavailable,
                HttpStatusCode.OK
            ]
        };
        await using var db = CreateDbContext();
        await SeedCompanyAsync(db, tenantId: 12, companyId: 77);
        var service = CreateService(handler, db, new ReportingServiceStub());

        var result = await service.ReplyAsync(
            12,
            77,
            [new AssistantMessage("user", "Summarize cash flow.")],
            CancellationToken.None);

        Assert.Equal("Try again succeeded.", result.Content);
        Assert.Equal(3, handler.RequestBodies.Count);
    }

    private static OllamaAssistantService CreateService(
        QueueHandler handler,
        AppDbContext db,
        IReportingService reports) =>
        new(
            new HttpClient(handler),
            Options.Create(new OllamaAssistantOptions
            {
                BaseUrl = "http://localhost:11434",
                Model = "qwen2.5:3b"
            }),
            db,
            reports,
            NullLogger<OllamaAssistantService>.Instance);

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub());
    }

    private static async Task SeedCompanyAsync(AppDbContext db, long tenantId, long companyId)
    {
        db.Companies.Add(new Company
        {
            Id = companyId,
            TenantId = tenantId,
            Code = "TEST",
            LegalName = "Test company",
            FunctionalCurrencyCode = "USD"
        });
        await db.SaveChangesAsync();
    }

    private sealed class QueueHandler(params string[] responses) : HttpMessageHandler
    {
        private readonly Queue<string> _responses = new(responses);
        public List<string> RequestBodies { get; } = [];
        public List<string?> RequestUris { get; } = [];
        public List<string?> ApiKeys { get; } = [];
        public HttpStatusCode ResponseStatus { get; init; } = HttpStatusCode.OK;
        public IReadOnlyList<HttpStatusCode> ResponseStatuses { get; init; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestBodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            RequestUris.Add(request.RequestUri?.AbsoluteUri);
            ApiKeys.Add(request.Headers.TryGetValues("x-goog-api-key", out var values)
                ? values.SingleOrDefault()
                : null);
            var responseIndex = RequestBodies.Count - 1;
            var statusCode = responseIndex < ResponseStatuses.Count
                ? ResponseStatuses[responseIndex]
                : ResponseStatus;
            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(
                    _responses.Dequeue(),
                    Encoding.UTF8,
                    "application/json")
            };
        }
    }

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => 12;
        public long? UserId => 1;
    }

    private sealed class ReportingServiceStub : IReportingService
    {
        public (long CompanyId, DateOnly From, DateOnly To)? CashFlowRequest { get; private set; }

        public Task<CashFlowReportDto?> GetCashFlowAsync(
            long companyId,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken)
        {
            CashFlowRequest = (companyId, fromDate, toDate);
            var section = new CashFlowSectionDto(
                "Operating",
                42,
                0,
                42,
                [new CashFlowAccountFlowDto(1, "1000", "private-bank-account", 42, 0, 42)]);
            var emptySection = new CashFlowSectionDto("Empty", 0, 0, 0, []);
            return Task.FromResult<CashFlowReportDto?>(new CashFlowReportDto(
                companyId,
                "USD",
                fromDate,
                toDate,
                [],
                new DirectCashFlowDto(section, emptySection, emptySection, emptySection, 42),
                new IndirectCashFlowDto(0, 0, 0, 42, 0, 0, 0, 0, 0, 42, 42, 0),
                0,
                42,
                42));
        }

        public Task<IReadOnlyList<CashFlowAccountDto>> GetCashFlowAccountsAsync(long companyId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CashFlowCategoryDto?> UpdateCashFlowCategoryAsync(
            long companyId,
            long accountId,
            CashFlowCategoryRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<RetainedEarningsRollForwardDto?> GetRetainedEarningsRollForwardAsync(
            long companyId,
            long fiscalYearId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<TrialBalanceReportDto?> GetTrialBalanceAsync(
            long companyId,
            DateOnly? fromDate,
            DateOnly? toDate,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IncomeStatementReportDto?> GetIncomeStatementAsync(
            long companyId,
            DateOnly? fromDate,
            DateOnly? toDate,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<BalanceSheetReportDto?> GetBalanceSheetAsync(
            long companyId,
            DateOnly asOfDate,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AgingReportDto?> GetReceivablesAgingAsync(long companyId, DateOnly asOfDate, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<InstallmentAgingReportDto?> GetInstallmentAgingAsync(long companyId, DateOnly asOfDate, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<InventoryValuationReportDto?> GetInventoryValuationAsync(long companyId, DateOnly asOfDate, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<InventoryMovementReportDto?> GetInventoryMovementsAsync(
            long companyId,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<TaxSummaryReportDto?> GetTaxSummaryAsync(
            long companyId,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SalesPurchasingAnalysisReportDto?> GetSalesAnalysisAsync(
            long companyId,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SalesPurchasingAnalysisReportDto?> GetPurchasingAnalysisAsync(
            long companyId,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CustomerStatementReportDto?> GetCustomerStatementAsync(
            long companyId,
            long customerId,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<FixedAssetDepreciationReportDto?> GetFixedAssetDepreciationAsync(
            long companyId,
            DateOnly asOfDate,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AgingReportDto?> GetPayablesAgingAsync(long companyId, DateOnly asOfDate, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
