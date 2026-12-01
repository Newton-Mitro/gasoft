export type CostingMethod = 'FIFO' | 'AVCO';

export interface Item {
  id: number;
  categoryId: number;
  sku: string;
  name: string;
  description: string | null;
  baseUnitCode: string;
  costingMethod: CostingMethod;
  unitSellingPrice: number | null;
  sellingPriceCurrencyCode: string | null;
  imageUrl: string | null;
}

export interface ItemPayload {
  categoryId: number;
  sku: string;
  name: string;
  description: string | null;
  baseUnitCode: string;
  costingMethod: CostingMethod;
  unitSellingPrice: number | null;
}
