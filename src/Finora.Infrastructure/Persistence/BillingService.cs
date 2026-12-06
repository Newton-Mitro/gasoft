using Finora.Application.Abstractions;
using Finora.Application.Billing;
using Finora.Application.Common;
using Finora.Application.Inventory;
using Finora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Finora.Infrastructure.Persistence;

public sealed partial class BillingService(
    AppDbContext db,
    ICurrentTenant currentTenant,
    IInventoryService inventory) : IBillingService, IInstallmentSaleService
{
    private const decimal MaximumAmount = 99_999_999_999_999.999999m;
}
