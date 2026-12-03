import { Injectable } from '@angular/core';

export interface CommerceCartEntry {
  productId: number;
  quantity: number;
  variantOptions: Record<string, string>;
}

@Injectable({ providedIn: 'root' })
export class CommerceCartService {
  private readonly carts = new Map<string, Map<string, CommerceCartEntry>>();

  forStore(storeSlug: string): Map<string, CommerceCartEntry> {
    const key = storeSlug.trim().toLowerCase();
    let cart = this.carts.get(key);
    if (!cart) {
      cart = new Map<string, CommerceCartEntry>();
      this.carts.set(key, cart);
    }

    return cart;
  }
}
