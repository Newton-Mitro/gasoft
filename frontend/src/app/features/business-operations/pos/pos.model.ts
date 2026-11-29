export interface PosSaleLinePayload {
  itemId: number;
  description: string;
  revenueAccountId: number;
  taxCodeId: number | null;
  quantity: number;
  unitPrice: number;
}

export interface PosSalePayload {
  partyId: number;
  invoiceNumber: string;
  paymentNumber: string;
  saleDate: string;
  currencyCode: string;
  exchangeRate: number;
  lines: PosSaleLinePayload[];
  warehouseId: number;
  journalId: number;
  accountingPeriodId: number;
  receivableAccountId: number;
  taxAccounts: Array<{ taxCodeId: number; accountId: number }>;
  settlementAccountId: number;
  inventoryAccountId: number;
  costOfGoodsSoldAccountId: number;
  loyaltyLiabilityAccountId: number;
  loyaltyExpenseAccountId: number;
  discountType: 'None' | 'Percentage' | 'Fixed';
  discountValue: number;
  pointsToRedeem: number;
  tenders: PosPaymentTender[];
}

export interface PosPaymentTender {
  method: 'Cash' | 'Card' | 'Bank transfer' | 'Mobile wallet' | 'Other';
  amount: number;
  settlementAccountId: number;
}

export interface PosSaleQuotePayload {
  partyId: number;
  saleDate: string;
  currencyCode: string;
  exchangeRate: number;
  lines: PosSaleLinePayload[];
  discountType: 'None' | 'Percentage' | 'Fixed';
  discountValue: number;
  pointsToRedeem: number;
}

export interface PosSaleQuote {
  subtotal: number | string;
  discountAmount: number | string;
  netTotal: number | string;
  taxTotal: number | string;
  grandTotal: number | string;
  availablePoints: number;
  pointsRedeemed: number;
  pointsRedemptionAmount: number | string;
  amountDue: number | string;
  pointsEarned: number;
}

export interface PosSettings {
  warehouseId: number | null;
  journalId: number | null;
  accountingPeriodId: number | null;
  revenueAccountId: number | null;
  receivableAccountId: number | null;
  settlementAccountId: number | null;
  taxCodeId: number | null;
  taxAccountId: number | null;
  inventoryAccountId: number | null;
  costOfGoodsSoldAccountId: number | null;
  cardSettlementAccountId: number | null;
  bankTransferSettlementAccountId: number | null;
  mobileWalletSettlementAccountId: number | null;
  otherSettlementAccountId: number | null;
  loyaltyLiabilityAccountId: number | null;
  loyaltyExpenseAccountId: number | null;
}

export interface PosSaleResult {
  invoice: {
    id: number;
    invoiceNumber: string;
    grandTotal: number | string;
    currencyCode: string;
    lines: Array<{
      description: string;
      quantity: number | string;
      grossAmount: number | string;
    }>;
  };
  payments: Array<{
    id: number;
    paymentNumber: string;
    paymentMethod: string | null;
    amount: number | string;
    status: string;
  }>;
  discountAmount: number | string;
  pointsRedeemed: number;
  pointsRedemptionAmount: number | string;
  pointsEarned: number;
  pointsBalance: number;
  payment: {
    id: number;
    paymentNumber: string;
    status: string;
  };
}
