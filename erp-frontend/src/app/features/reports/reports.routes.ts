import { Routes } from '@angular/router';

export const REPORTS_ROUTES: Routes = [
  { path: 'reports/trial-balance', loadComponent: () => import('./statements/report-pages/report-pages.component').then(module => module.TrialBalancePageComponent), data: { page: 'trial-balance' } },
  { path: 'reports/retained-earnings', loadComponent: () => import('./additional-reports/additional-reports.page').then(module => module.AdditionalReportsPageComponent), data: { page: 'retained-earnings', reportKind: 'retained-earnings' } },
  { path: 'reports/income-statement', loadComponent: () => import('./statements/report-pages/report-pages.component').then(module => module.IncomeStatementPageComponent), data: { page: 'income-statement' } },
  { path: 'reports/balance-sheet', loadComponent: () => import('./statements/report-pages/report-pages.component').then(module => module.BalanceSheetPageComponent), data: { page: 'balance-sheet' } },
  { path: 'reports/inventory-valuation', loadComponent: () => import('./additional-reports/additional-reports.page').then(module => module.AdditionalReportsPageComponent), data: { page: 'inventory-valuation', reportKind: 'inventory-valuation' } },
  { path: 'reports/inventory-movements', loadComponent: () => import('./additional-reports/additional-reports.page').then(module => module.AdditionalReportsPageComponent), data: { page: 'inventory-movements', reportKind: 'inventory-movements' } },
  { path: 'reports/tax-summary', loadComponent: () => import('./additional-reports/additional-reports.page').then(module => module.AdditionalReportsPageComponent), data: { page: 'tax-summary', reportKind: 'tax-summary' } },
  { path: 'reports/sales-analysis', loadComponent: () => import('./additional-reports/additional-reports.page').then(module => module.AdditionalReportsPageComponent), data: { page: 'sales-analysis', reportKind: 'sales-analysis' } },
  { path: 'reports/purchasing-analysis', loadComponent: () => import('./additional-reports/additional-reports.page').then(module => module.AdditionalReportsPageComponent), data: { page: 'purchasing-analysis', reportKind: 'purchasing-analysis' } },
  { path: 'reports/customer-statement', loadComponent: () => import('./additional-reports/additional-reports.page').then(module => module.AdditionalReportsPageComponent), data: { page: 'customer-statement', reportKind: 'customer-statement' } },
  { path: 'reports/fixed-asset-depreciation', loadComponent: () => import('./additional-reports/additional-reports.page').then(module => module.AdditionalReportsPageComponent), data: { page: 'fixed-asset-depreciation', reportKind: 'fixed-asset-depreciation' } },
  { path: 'reports/budget-vs-actual', loadComponent: () => import('./budget/budget-page/budget.page').then(module => module.BudgetPageComponent), data: { page: 'budget-vs-actual' } },
  { path: 'reports/cash-flow', loadComponent: () => import('./cash-flow/cash-flow-page/cash-flow.page').then(module => module.CashFlowPageComponent), data: { page: 'cash-flow' } },
  { path: 'reports/receivables-aging', loadComponent: () => import('./aging/aging-report-page/aging-report.page').then(module => module.AgingReportPageComponent), data: { page: 'receivables-aging', agingKind: 'receivables' } },
  { path: 'reports/payables-aging', loadComponent: () => import('./aging/aging-report-page/aging-report.page').then(module => module.AgingReportPageComponent), data: { page: 'payables-aging', agingKind: 'payables' } },
  { path: 'reports/installment-aging', loadComponent: () => import('./installments/installment-aging-page/installment-aging.page').then(module => module.InstallmentAgingPageComponent), data: { page: 'installment-aging' } },
  { path: 'reports/consolidation/groups/create', loadComponent: () => import('./consolidation/consolidation-page/consolidation.page').then(module => module.ConsolidationPageComponent), data: { page: 'consolidation', view: 'create-group' } },
  { path: 'reports/consolidation/groups/:groupId/edit', loadComponent: () => import('./consolidation/consolidation-page/consolidation.page').then(module => module.ConsolidationPageComponent), data: { page: 'consolidation', view: 'edit-group' } },
  { path: 'reports/consolidation', loadComponent: () => import('./consolidation/consolidation-page/consolidation.page').then(module => module.ConsolidationPageComponent), data: { page: 'consolidation' } },
];
