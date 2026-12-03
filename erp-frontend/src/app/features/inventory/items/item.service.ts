import { HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../../core/api.service';
import { PagedResult } from '../../../shared/models/paged-result.model';
import { parsePagedResult } from '../../../shared/utils/paged-result';
import { Item, ItemPayload } from './item.model';

@Injectable({ providedIn: 'root' })
export class ItemService {
  constructor(private readonly api: ApiService) {}

  getAll(): Observable<Item[]> {
    return this.api.get<unknown>('items', true).pipe(map(toItems));
  }

  getPage(
    page: number,
    pageSize: number,
    search = '',
    categoryId: number | null = null,
  ): Observable<PagedResult<Item>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (search.trim()) params = params.set('search', search.trim());
    if (categoryId !== null) params = params.set('categoryId', categoryId);
    return this.api.get<unknown>('items/page', true, params)
      .pipe(map(result => parsePagedResult(result, isItem, 'inventory items')));
  }

  getById(id: number): Observable<Item> {
    return this.api.get<Item>(`items/${id}`);
  }

  create(payload: ItemPayload): Observable<Item> {
    return this.api.post<Item>('items', payload);
  }

  update(id: number, payload: ItemPayload): Observable<Item> {
    return this.api.put<Item>(`items/${id}`, payload);
  }

  uploadImage(id: number, image: File): Observable<Item> {
    const formData = new FormData();
    formData.append('image', image);
    return this.api.post<Item>(`items/${id}/image`, formData);
  }
}

function toItems(result: unknown): Item[] {
  if (!Array.isArray(result)) throw new Error('The inventory items response has an unsupported format.');
  if (!result.every(isItem)) throw new Error('The inventory items response contains an invalid record.');
  return result;
}

function isItem(value: unknown): value is Item {
  if (!value || typeof value !== 'object') return false;
  const row = value as Record<string, unknown>;
  return Number.isSafeInteger(row['id']) &&
    Number.isSafeInteger(row['categoryId']) &&
  Number.isSafeInteger(row['taxCategoryId']) &&
    typeof row['sku'] === 'string' &&
    typeof row['name'] === 'string' &&
    (row['description'] === null || typeof row['description'] === 'string') &&
    typeof row['baseUnitCode'] === 'string' &&
    (row['costingMethod'] === 'FIFO' || row['costingMethod'] === 'AVCO') &&
    (row['unitSellingPrice'] === null ||
      typeof row['unitSellingPrice'] === 'number' && Number.isFinite(row['unitSellingPrice'])) &&
    (row['sellingPriceCurrencyCode'] === null ||
      typeof row['sellingPriceCurrencyCode'] === 'string') &&
    (row['imageUrl'] === null || typeof row['imageUrl'] === 'string');
}
