import { Injectable } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class CommerceCartService {
  private readonly carts = new Map<string, Map<number, number>>();

  forStore(storeSlug: string): Map<number, number> {
    const key = storeSlug.trim().toLowerCase();
    let cart = this.carts.get(key);
    if (!cart) {
      cart = new Map<number, number>();
      this.carts.set(key, cart);
    }

    return cart;
  }
}
