import { Routes } from '@angular/router';

type PartyKind = 'customer' | 'supplier';

const loadPartiesPage = () =>
  import('./parties-page/parties.page').then(module => module.PartiesPageComponent);

function partyRoute(
  path: string,
  partyType: PartyKind | null = null,
  view?: 'create' | 'edit',
) {
  return {
    path,
    loadComponent: loadPartiesPage,
    data: {
      page: 'parties',
      ...(partyType ? { partyType } : {}),
      ...(view ? { view } : {}),
    },
  };
}

export const PARTIES_ROUTES: Routes = [
  partyRoute('customers/create', 'customer', 'create'),
  partyRoute('customers/:recordId/edit', 'customer', 'edit'),
  partyRoute('customers', 'customer'),
  partyRoute('suppliers/create', 'supplier', 'create'),
  partyRoute('suppliers/:recordId/edit', 'supplier', 'edit'),
  partyRoute('suppliers', 'supplier'),
  partyRoute('parties/create', null, 'create'),
  partyRoute('parties/:recordId/edit', null, 'edit'),
  partyRoute('parties'),
];
