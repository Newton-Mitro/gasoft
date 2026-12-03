export type CostingMethod = 'FIFO' | 'AVCO';

export interface Item {
  id: number;
  categoryId: number;
  taxCategoryId: number;
  sku: string;
  name: string;
  description: string | null;
  baseUnitCode: string;
  costingMethod: CostingMethod;
  unitSellingPrice: number | null;
  sellingPriceCurrencyCode: string | null;
  imageUrl: string | null;
  variantOptions?: ItemVariantOption[];
}

export interface ItemVariantOption {
  name: string;
  values: string[];
}

export interface ItemPayload {
  categoryId: number;
  taxCategoryId: number;
  sku: string;
  name: string;
  description: string | null;
  baseUnitCode: string;
  costingMethod: CostingMethod;
  unitSellingPrice: number | null;
  variantOptions: ItemVariantOption[];
}
