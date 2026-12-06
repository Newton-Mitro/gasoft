using Finora.Application.Abstractions;

namespace Finora.Infrastructure.Persistence;

public sealed partial class JournalEntryService : AccountingServiceBase, IJournalEntryService
{
    public JournalEntryService(AppDbContext db, ICurrentTenant currentTenant)
        : base(db, currentTenant)
    {
    }
}
