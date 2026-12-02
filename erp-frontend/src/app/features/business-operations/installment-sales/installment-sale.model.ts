export interface InstallmentSaleSummary {
  id: number;
  planNumber: string;
  status: string;
  salesInvoiceId: number;
  invoiceNumber: string;
  customerId: number;
  customerName: string;
  currencyCode: string;
  principalAmount: number;
  paidAmount: number;
  remainingAmount: number;
  nextDueDate: string | null;
  overdueAmount: number;
  cadence: string;
  installmentCount: number;
  revision: number;
}

export interface InstallmentEligibleInvoice {
  id: number;
  revision: number;
  customerId: number;
  customerName: string;
  invoiceNumber: string;
  invoiceDate: string;
  currencyCode: string;
  grandTotal: number;
  outstandingAmount: number;
}

export interface Installment {
  id: number;
  sequence: number;
  dueDate: string;
  scheduledAmount: number;
  paidAmount: number;
  remainingAmount: number;
  state: string;
}

export interface InstallmentSale {
  id: number;
  planNumber: string;
  status: string;
  salesInvoiceId: number;
  invoiceNumber: string;
  customerId: number;
  customerName: string;
  currencyCode: string;
  invoiceDate: string;
  invoiceTotal: number;
  principalAmount: number;
  downPaymentAmount: number;
  paidAmount: number;
  remainingAmount: number;
  firstDueDate: string;
  cadence: string;
  installmentCount: number;
  revision: number;
  installments: Installment[];
}

export interface InstallmentSalePayload {
  salesInvoiceId: number;
  invoiceRevision: number;
  downPaymentAmount: number;
  installmentCount: number;
  cadence: 'Monthly' | 'Weekly';
}

export interface InstallmentCollectionPayload {
  expectedRevision: number;
  paymentNumber: string;
  paymentDate: string;
  paymentMethod: string;
  journalId: number;
  accountingPeriodId: number;
  cashAccountId: number;
  controlAccountId: number;
  allocations: Array<{ installmentId: number; amount: number }>;
}

export interface InstallmentSchedulePayload {
  expectedRevision: number;
  dueDates: Array<{ installmentId: number; dueDate: string }>;
}

export interface InstallmentPayment {
  id: number;
  paymentNumber: string;
  amount: number;
  status: string;
}

export interface InstallmentCollection {
  plan: InstallmentSale;
  payment: InstallmentPayment;
}
