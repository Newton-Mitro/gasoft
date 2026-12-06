using Finora.Application.Abstractions;
using Finora.Application.Accounting;
using Finora.Application.Common;
using Finora.Domain.Entities;
using Finora.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Finora.Infrastructure.Persistence;

public sealed partial class AccountingService : AccountingServiceBase, IAccountingService
{
    private static readonly string[] AccountTypes = ["Asset", "Liability", "Equity", "Revenue", "Expense"];
    private static readonly string[] JournalTypes = ["General", "Sales", "Purchase", "Bank", "Cash"];
    private readonly IJournalEntryService journalEntries;

    public AccountingService(
        AppDbContext db,
        ICurrentTenant currentTenant,
        IJournalEntryService journalEntries)
        : base(db, currentTenant)
    {
        this.journalEntries = journalEntries;
    }
}
