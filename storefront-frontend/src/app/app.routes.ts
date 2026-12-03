import { Routes } from '@angular/router';

const loadStorefront = () =>
  import('./features/commerce/commerce-storefront').then(module => module.CommerceStorefront);

export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    data: { page: 'home' },
    loadComponent: loadStorefront,
  },
  {
    path: 'collection',
    data: { page: 'collection' },
    loadComponent: loadStorefront,
  },
  {
    path: 'about',
    data: { page: 'about' },
    loadComponent: loadStorefront,
  },
  {
    path: 'cart',
    data: { page: 'cart' },
    loadComponent: loadStorefront,
  },
  {
    path: 'checkout',
    data: { page: 'checkout' },
    loadComponent: loadStorefront,
  },
  {
    path: 'account/profile',
    pathMatch: 'full',
    data: { page: 'profile' },
    loadComponent: loadStorefront,
  },
  {
    path: 'account/orders',
    pathMatch: 'full',
    data: { page: 'orders' },
    loadComponent: loadStorefront,
  },
  {
    path: 'account',
    pathMatch: 'full',
    data: { page: 'account' },
    loadComponent: loadStorefront,
  },
  {
    path: 'shop/:storeSlug/order/:orderNumber',
    loadComponent: loadStorefront,
  },
  {
    path: 'shop/:storeSlug/product/:productId',
    data: { page: 'product' },
    loadComponent: loadStorefront,
  },
  {
    path: 'shop/:storeSlug/collection',
    data: { page: 'collection' },
    loadComponent: loadStorefront,
  },
  {
    path: 'shop/:storeSlug/about',
    data: { page: 'about' },
    loadComponent: loadStorefront,
  },
  {
    path: 'shop/:storeSlug/cart',
    data: { page: 'cart' },
    loadComponent: loadStorefront,
  },
  {
    path: 'shop/:storeSlug/checkout',
    data: { page: 'checkout' },
    loadComponent: loadStorefront,
  },
  {
    path: 'shop/:storeSlug/account/profile',
    pathMatch: 'full',
    data: { page: 'profile' },
    loadComponent: loadStorefront,
  },
  {
    path: 'shop/:storeSlug/account/orders',
    pathMatch: 'full',
    data: { page: 'orders' },
    loadComponent: loadStorefront,
  },
  {
    path: 'shop/:storeSlug/account',
    pathMatch: 'full',
    data: { page: 'account' },
    loadComponent: loadStorefront,
  },
  {
    path: 'product/:productId',
    data: { page: 'product' },
    loadComponent: loadStorefront,
  },
  {
    path: 'shop/:storeSlug',
    data: { page: 'home' },
    loadComponent: loadStorefront,
  },
  {
    path: '**',
    loadComponent: () => import('./storefront-home').then(module => module.StorefrontHome),
  },
];
