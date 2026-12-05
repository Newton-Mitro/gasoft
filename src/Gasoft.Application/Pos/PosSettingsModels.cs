using Gasoft.Application.Billing;

namespace Gasoft.Application.Pos;

public sealed record PosSettingsDto(
    long? WarehouseId,
    long? JournalId,
    long? AccountingPeriodId,
    long? RevenueAccountId,
    long? ReceivableAccountId,
    long? SettlementAccountId,
    long? TaxCodeId,
    long? TaxAccountId,
    long? InventoryAccountId,
    long? CostOfGoodsSoldAccountId,
    long? CardSettlementAccountId,
    long? BankTransferSettlementAccountId,
    long? MobileWalletSettlementAccountId,
    long? OtherSettlementAccountId,
    long? LoyaltyLiabilityAccountId,
    long? LoyaltyExpenseAccountId,
    IReadOnlyList<TaxAccountMapping> TaxAccounts,
    long? ShippingRevenueAccountId)
{
    public bool TaxCalculationEnabled { get; init; } = true;
    public bool LoyaltyEnabled { get; init; } = true;
}

public sealed record SavePosSettingsRequest(
    long? WarehouseId,
    long? JournalId,
    long? AccountingPeriodId,
    long? RevenueAccountId,
    long? ReceivableAccountId,
    long? SettlementAccountId,
    long? TaxCodeId,
    long? TaxAccountId,
    long? InventoryAccountId,
    long? CostOfGoodsSoldAccountId,
    long? CardSettlementAccountId,
    long? BankTransferSettlementAccountId,
    long? MobileWalletSettlementAccountId,
    long? OtherSettlementAccountId,
    long? LoyaltyLiabilityAccountId,
    long? LoyaltyExpenseAccountId,
    IReadOnlyList<TaxAccountMapping>? TaxAccounts = null,
    long? ShippingRevenueAccountId = null);

public sealed class PosSettingsValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("The POS settings request is invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}
