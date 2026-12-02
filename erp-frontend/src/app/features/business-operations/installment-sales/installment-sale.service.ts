import { HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../../core/api.service';
import { PagedResult } from '../../../shared/models/paged-result.model';
import { parsePagedResult } from '../../../shared/utils/paged-result';
import {
  InstallmentCollection,
  InstallmentCollectionPayload,
  InstallmentEligibleInvoice,
  Installment,
  InstallmentSale,
  InstallmentSalePayload,
  InstallmentSaleSummary,
  InstallmentSchedulePayload,
} from './installment-sale.model';

const ENDPOINT = 'installment-sales';

@Injectable({ providedIn: 'root' })
export class InstallmentSaleService {
  constructor(private readonly api: ApiService) {}

  getPage(
    page: number,
    pageSize: number,
    search: string,
    status: string,
  ): Observable<PagedResult<InstallmentSaleSummary>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (search.trim()) params = params.set('search', search.trim());
    if (status) params = params.set('status', status);
    return this.api.get<unknown>(`${ENDPOINT}/page`, true, params).pipe(
      map(result => parsePagedResult(result, isInstallmentSummary, 'installment sales')),
    );
  }

  getEligibleInvoices(
    page: number,
    pageSize: number,
    search: string,
  ): Observable<PagedResult<InstallmentEligibleInvoice>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (search.trim()) params = params.set('search', search.trim());
    return this.api.get<unknown>(`${ENDPOINT}/eligible-invoices/page`, true, params).pipe(
      map(result => parsePagedResult(result, isEligibleInvoice, 'eligible invoices')),
    );
  }

  getById(id: number): Observable<InstallmentSale> {
    return this.api.get<unknown>(`${ENDPOINT}/${id}`, true).pipe(
      map(result => {
        if (!isInstallmentSale(result)) throw new Error('The installment sale response is invalid.');
        return result;
      }),
    );
  }

  create(payload: InstallmentSalePayload): Observable<InstallmentSale> {
    return this.api.post<unknown>(ENDPOINT, payload, true).pipe(
      map(result => {
        if (!isInstallmentSale(result)) throw new Error('The installment sale response is invalid.');
        return result;
      }),
    );
  }

  collect(id: number, payload: InstallmentCollectionPayload): Observable<InstallmentCollection> {
    return this.api.post<unknown>(`${ENDPOINT}/${id}/collections`, payload, true).pipe(
      map(result => {
        if (!isInstallmentCollection(result)) throw new Error('The installment collection response is invalid.');
        return result;
      }),
    );
  }

  reschedule(id: number, payload: InstallmentSchedulePayload): Observable<InstallmentSale> {
    return this.api.put<unknown>(`${ENDPOINT}/${id}/schedule`, payload, true).pipe(
      map(result => {
        if (!isInstallmentSale(result)) throw new Error('The installment sale response is invalid.');
        return result;
      }),
    );
  }

  cancel(id: number, expectedRevision: number): Observable<InstallmentSale> {
    return this.api.post<unknown>(`${ENDPOINT}/${id}/cancel`, { expectedRevision }, true).pipe(
      map(result => {
        if (!isInstallmentSale(result)) throw new Error('The installment sale response is invalid.');
        return result;
      }),
    );
  }
}

function isInstallmentSummary(value: unknown): value is InstallmentSaleSummary {
  if (!isRecord(value)) return false;
  return isId(value['id']) &&
    typeof value['planNumber'] === 'string' &&
    typeof value['status'] === 'string' &&
    isId(value['salesInvoiceId']) &&
    typeof value['invoiceNumber'] === 'string' &&
    isId(value['customerId']) &&
    typeof value['customerName'] === 'string' &&
    typeof value['currencyCode'] === 'string' &&
    isNumber(value['principalAmount']) &&
    isNumber(value['paidAmount']) &&
    isNumber(value['remainingAmount']) &&
    (value['nextDueDate'] === null || typeof value['nextDueDate'] === 'string') &&
    isNumber(value['overdueAmount']) &&
    typeof value['cadence'] === 'string' &&
    isId(value['installmentCount']) &&
    isId(value['revision']);
}

function isEligibleInvoice(value: unknown): value is InstallmentEligibleInvoice {
  if (!isRecord(value)) return false;
  return isId(value['id']) &&
    isId(value['revision']) &&
    isId(value['customerId']) &&
    typeof value['customerName'] === 'string' &&
    typeof value['invoiceNumber'] === 'string' &&
    typeof value['invoiceDate'] === 'string' &&
    typeof value['currencyCode'] === 'string' &&
    isNumber(value['grandTotal']) &&
    isNumber(value['outstandingAmount']);
}

function isInstallmentSale(value: unknown): value is InstallmentSale {
  if (!isRecord(value)) return false;
  return isId(value['id']) &&
    typeof value['planNumber'] === 'string' &&
    typeof value['status'] === 'string' &&
    isId(value['salesInvoiceId']) &&
    typeof value['invoiceNumber'] === 'string' &&
    isId(value['customerId']) &&
    typeof value['customerName'] === 'string' &&
    typeof value['currencyCode'] === 'string' &&
    typeof value['invoiceDate'] === 'string' &&
    isNumber(value['invoiceTotal']) &&
    isNumber(value['principalAmount']) &&
    isNumber(value['downPaymentAmount']) &&
    isNumber(value['paidAmount']) &&
    isNumber(value['remainingAmount']) &&
    typeof value['firstDueDate'] === 'string' &&
    typeof value['cadence'] === 'string' &&
    isId(value['installmentCount']) &&
    isId(value['revision']) &&
    Array.isArray(value['installments']) &&
    value['installments'].every(isInstallment);
}

function isInstallment(value: unknown): value is Installment {
  if (!isRecord(value)) return false;
  return isId(value['id']) &&
    isId(value['sequence']) &&
    typeof value['dueDate'] === 'string' &&
    isNumber(value['scheduledAmount']) &&
    isNumber(value['paidAmount']) &&
    isNumber(value['remainingAmount']) &&
    typeof value['state'] === 'string';
}

function isInstallmentCollection(value: unknown): value is InstallmentCollection {
  if (!isRecord(value) || !isInstallmentSale(value['plan']) || !isRecord(value['payment'])) return false;
  const payment = value['payment'];
  return isId(payment['id']) &&
    typeof payment['paymentNumber'] === 'string' &&
    isNumber(payment['amount']) &&
    typeof payment['status'] === 'string';
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return Boolean(value && typeof value === 'object' && !Array.isArray(value));
}

function isId(value: unknown): value is number {
  return Number.isSafeInteger(value) && Number(value) > 0;
}

function isNumber(value: unknown): value is number {
  return typeof value === 'number' && Number.isFinite(value);
}
