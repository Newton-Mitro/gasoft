using System.Net;
using System.Text;
using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Application.Assistant;
using Finora.Application.Budgets;
using Finora.Application.Consolidation;
using Finora.Application.Reports;
using Finora.Domain.Entities;
using Finora.Infrastructure.Assistant;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Tests;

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
            [
                "get_trial_balance",
                "get_retained_earnings",
                "get_income_statement",
                "get_balance_sheet",
                "get_budget_vs_actual",
                "get_cash_flow",
                "get_inventory_valuation",
                "get_inventory_movements",
                "get_tax_summary",
                "get_sales_analysis",
                "get_purchasing_analysis",
                "get_customer_statement",
                "get_receivables_aging",
                "get_payables_aging",
                "get_installment_aging",
                "get_fixed_asset_depreciation",
                "get_consolidation_report"
            ],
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
        Assert.Contains("Inventory movements:", result.Content, StringComparison.Ordinal);
        Assert.Contains("Consolidated trial balance:", result.Content, StringComparison.Ordinal);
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

        foreach (var report in new[]
        {
            "trial balance",
            "retained earnings",
            "income statement",
            "balance sheet",
            "budget vs. actual",
            "cash flow",
            "inventory valuation",
            "inventory movements",
            "tax summary",
            "sales analysis",
            "purchasing analysis",
            "customer statement",
            "receivables aging",
            "payables aging",
            "installment aging",
            "fixed-asset depreciation",
            "consolidated trial balance"
        })
            Assert.Contains($"{report}:", result.Content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Summarize my trial balance from 2026-01-01 to 2026-01-31", result.Content, StringComparison.Ordinal);
        Assert.Empty(result.Sources);
        Assert.Empty(handler.RequestBodies);
    }

    [Fact]
    public async Task ReplyAsync_resolves_customer_name_and_returns_statement_source()
    {
        var handler = new QueueHandler(
            """{"message":{"role":"assistant","tool_calls":[{"function":{"name":"get_customer_statement","arguments":{"customer":"Northwind","fromDate":"2026-01-01","toDate":"2026-01-31"}}}]}}""",
            """{"message":{"role":"assistant","content":"Northwind's opening balance was 10 USD and closing balance was 25 USD."}}""");
        await using var db = CreateDbContext();
        await SeedCompanyAsync(db, tenantId: 12, companyId: 77);
        db.Parties.Add(new Party
        {
            Id = 81,
            TenantId = 12,
            PartyNo = "C-81",
            DisplayName = "Northwind",
            IsCustomer = true
        });
        await db.SaveChangesAsync();
        var reports = new ReportingServiceStub();
        var service = CreateService(handler, db, reports);

        var result = await service.ReplyAsync(
            12,
            77,
            [new AssistantMessage("user", "Show Northwind's January statement.")],
            CancellationToken.None);

        Assert.Contains("closing balance was 25 USD", result.Content, StringComparison.Ordinal);
        var source = Assert.Single(result.Sources);
        Assert.Equal("/reports/customer-statement", source.Path);
        Assert.Equal("81", source.QueryParams["customerId"]);
        Assert.Equal("2026-01-01", source.QueryParams["fromDate"]);
        Assert.Equal((77L, 81L, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)), reports.CustomerStatementRequest);
    }

    [Fact]
    public async Task ReplyAsync_resolves_fiscal_year_label_and_returns_retained_earnings_source()
    {
        var handler = new QueueHandler(
            """{"message":{"role":"assistant","tool_calls":[{"function":{"name":"get_retained_earnings","arguments":{"fiscalYear":"FY2026"}}}]}}""",
            """{"message":{"role":"assistant","content":"Ending retained earnings are 250 USD."}}""");
        await using var db = CreateDbContext();
        await SeedCompanyAsync(db, tenantId: 12, companyId: 77);
        db.FiscalYears.Add(new FiscalYear
        {
            Id = 50,
            TenantId = 12,
            CompanyId = 77,
            StartsOn = new DateOnly(2026, 1, 1),
            EndsOn = new DateOnly(2026, 12, 31)
        });
        await db.SaveChangesAsync();
        var reports = new ReportingServiceStub();
        var service = CreateService(handler, db, reports);

        var result = await service.ReplyAsync(
            12,
            77,
            [new AssistantMessage("user", "Show retained earnings for FY2026.")],
            CancellationToken.None);

        Assert.Contains("250 USD", result.Content, StringComparison.Ordinal);
        var source = Assert.Single(result.Sources);
        Assert.Equal("/reports/retained-earnings", source.Path);
        Assert.Equal("50", source.QueryParams["fiscalYearId"]);
        Assert.Equal((77L, 50L), reports.RetainedEarningsRequest);
    }

    [Fact]
    public async Task ReplyAsync_resolves_budget_name_and_returns_budget_source()
    {
        var handler = new QueueHandler(
            """{"message":{"role":"assistant","tool_calls":[{"function":{"name":"get_budget_vs_actual","arguments":{"budget":"FY2026 Budget"}}}]}}""",
            """{"message":{"role":"assistant","content":"The budgeted net income is 100 USD."}}""");
        await using var db = CreateDbContext();
        await SeedCompanyAsync(db, tenantId: 12, companyId: 77);
        db.Budgets.Add(new Budget
        {
            Id = 101,
            TenantId = 12,
            CompanyId = 77,
            FiscalYearId = 50,
            Name = "FY2026 Budget"
        });
        await db.SaveChangesAsync();
        var budgetService = new BudgetServiceStub();
        var service = CreateService(handler, db, new ReportingServiceStub(), budgetService);

        var result = await service.ReplyAsync(
            12,
            77,
            [new AssistantMessage("user", "How is the FY2026 Budget performing?")],
            CancellationToken.None);

        Assert.Contains("100 USD", result.Content, StringComparison.Ordinal);
        var source = Assert.Single(result.Sources);
        Assert.Equal("/reports/budget-vs-actual", source.Path);
        Assert.Equal("101", source.QueryParams["budgetId"]);
        Assert.Equal((77L, 101L), budgetService.Request);
    }

    [Fact]
    public async Task ReplyAsync_returns_consolidation_source_for_group_containing_selected_company()
    {
        var handler = new QueueHandler(
            """{"message":{"role":"assistant","tool_calls":[{"function":{"name":"get_consolidation_report","arguments":{"group":"North America","periodEnd":"2026-03-31"}}}]}}""",
            """{"message":{"role":"assistant","content":"The consolidated trial balance is balanced in USD."}}""");
        await using var db = CreateDbContext();
        await SeedCompanyAsync(db, tenantId: 12, companyId: 77);
        var consolidations = new ConsolidationServiceStub(
        [
            new ConsolidationGroupResponse(
                5,
                "NA",
                "North America",
                "USD",
                [new ConsolidationCompanyResponse(77, "TEST", "Test company", "USD")])
        ]);
        var service = CreateService(
            handler, db, new ReportingServiceStub(), consolidations: consolidations);

        var result = await service.ReplyAsync(
            12,
            77,
            [new AssistantMessage("user", "Show the North America consolidation for March.")],
            CancellationToken.None);

        Assert.Contains("balanced in USD", result.Content, StringComparison.Ordinal);
        var source = Assert.Single(result.Sources);
        Assert.Equal("/reports/consolidation", source.Path);
        Assert.Equal("5", source.QueryParams["groupId"]);
        Assert.Equal("909", source.QueryParams["runId"]);
        Assert.Equal((5L, 909L), consolidations.RunRequest);
    }

    [Fact]
    public async Task ReplyAsync_rejects_consolidation_group_not_containing_selected_company()
    {
        var handler = new QueueHandler(
            """{"message":{"role":"assistant","tool_calls":[{"function":{"name":"get_consolidation_report","arguments":{"group":"Other group"}}}]}}""",
            """{"message":{"role":"assistant","content":"That group is not available for the selected company."}}""");
        await using var db = CreateDbContext();
        await SeedCompanyAsync(db, tenantId: 12, companyId: 77);
        var consolidations = new ConsolidationServiceStub(
        [
            new ConsolidationGroupResponse(
                5,
                "OTHER",
                "Other group",
                "USD",
                [new ConsolidationCompanyResponse(88, "OTHER", "Other company", "USD")])
        ]);
        var service = CreateService(
            handler, db, new ReportingServiceStub(), consolidations: consolidations);

        var result = await service.ReplyAsync(
            12,
            77,
            [new AssistantMessage("user", "Show the Other group consolidation.")],
            CancellationToken.None);

        Assert.Contains("not available", result.Content, StringComparison.Ordinal);
        Assert.Null(consolidations.RunRequest);
        Assert.Contains("does not include the selected company", handler.RequestBodies[1], StringComparison.Ordinal);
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
        IReportingService reports,
        IBudgetService? budgets = null,
        IConsolidationService? consolidations = null) =>
        new(
            new HttpClient(handler),
            Options.Create(new OllamaAssistantOptions
            {
                BaseUrl = "http://localhost:11434",
                Model = "qwen2.5:3b"
            }),
            db,
            reports,
            budgets ?? new BudgetServiceStub(),
            consolidations ?? new ConsolidationServiceStub(),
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
        public (long CompanyId, long FiscalYearId)? RetainedEarningsRequest { get; private set; }
        public (long CompanyId, long CustomerId, DateOnly From, DateOnly To)? CustomerStatementRequest { get; private set; }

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
            CancellationToken cancellationToken)
        {
            RetainedEarningsRequest = (companyId, fiscalYearId);
            return Task.FromResult<RetainedEarningsRollForwardDto?>(new RetainedEarningsRollForwardDto(
                companyId,
                "USD",
                fiscalYearId,
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 12, 31),
                1,
                "3000",
                "Retained earnings",
                100,
                200,
                50,
                250,
                0));
        }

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
            CancellationToken cancellationToken)
        {
            CustomerStatementRequest = (companyId, customerId, fromDate, toDate);
            return Task.FromResult<CustomerStatementReportDto?>(new CustomerStatementReportDto(
                companyId,
                customerId,
                "C-81",
                "Northwind",
                fromDate,
                toDate,
                [new CustomerStatementCurrencyDto(
                    "USD",
                    10,
                    [new CustomerStatementTransactionDto(
                        new DateOnly(2026, 1, 15),
                        "Invoice",
                        "INV-1",
                        "Sale",
                        15,
                        25)],
                    25)]));
        }

        public Task<FixedAssetDepreciationReportDto?> GetFixedAssetDepreciationAsync(
            long companyId,
            DateOnly asOfDate,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AgingReportDto?> GetPayablesAgingAsync(long companyId, DateOnly asOfDate, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class BudgetServiceStub : IBudgetService
    {
        public (long CompanyId, long BudgetId)? Request { get; private set; }

        public Task<BudgetWorkspaceDto?> GetWorkspaceAsync(
            long companyId,
            long? fiscalYearId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<BudgetDto?> CreateAsync(
            long companyId,
            CreateBudgetRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SaveLinesAsync(
            long companyId,
            long budgetId,
            IReadOnlyList<BudgetLineRequest>? lines,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> DeleteAsync(long companyId, long budgetId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<BudgetVsActualDto> GetBudgetVsActualAsync(
            long companyId,
            long budgetId,
            CancellationToken cancellationToken)
        {
            Request = (companyId, budgetId);
            return Task.FromResult(new BudgetVsActualDto(
                new BudgetDto(budgetId, "FY2026 Budget", 50),
                "USD",
                [new BudgetPeriodDto(1, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "Open")],
                [],
                new BudgetSummaryDto(0, 0, 0, 0, 100, 100)));
        }
    }

    private sealed class ConsolidationServiceStub : IConsolidationService
    {
        private readonly IReadOnlyList<ConsolidationGroupResponse> _groups;

        public ConsolidationServiceStub(IReadOnlyList<ConsolidationGroupResponse>? groups = null) =>
            _groups = groups ?? [];

        public (long GroupId, long RunId)? RunRequest { get; private set; }

        public Task<IReadOnlyList<ConsolidationGroupResponse>> GetGroupsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(_groups);

        public Task<IReadOnlyList<ConsolidationCompanyResponse>> GetCompaniesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ConsolidationCompanyResponse>>([]);

        public Task<ConsolidationGroupResponse?> CreateGroupAsync(
            ConsolidationGroupRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ConsolidationGroupResponse?> UpdateGroupAsync(
            long groupId,
            ConsolidationGroupRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ConsolidationRunSummaryDto>?> GetRunsAsync(
            long groupId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ConsolidationRunSummaryDto>?>(
                [new ConsolidationRunSummaryDto(909, new DateOnly(2026, 3, 31), "Finalized")]);

        public Task<ConsolidationRunResponse?> CreateRunAsync(
            long groupId,
            CreateConsolidationRunRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ConsolidationRunResponse?> GetRunAsync(
            long groupId,
            long runId,
            CancellationToken cancellationToken)
        {
            RunRequest = (groupId, runId);
            return Task.FromResult<ConsolidationRunResponse?>(new ConsolidationRunResponse(
                runId,
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 3, 31),
                "Finalized",
                "USD",
                [new ConsolidatedAccountResponse("1000", "Cash", 100, 100)],
                [],
                [],
                []));
        }

        public Task<bool> SaveEliminationsAsync(
            long groupId,
            long runId,
            SaveEliminationsRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<FinalizedConsolidationRunDto?> FinalizeRunAsync(
            long groupId,
            long runId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
