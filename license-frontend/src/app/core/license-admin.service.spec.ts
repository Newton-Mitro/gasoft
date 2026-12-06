import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { AssignLicenseRequest, LicenseAdminService } from './license-admin.service';

describe('LicenseAdminService', () => {
  let service: LicenseAdminService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(LicenseAdminService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('loads workspace licenses from the platform endpoint', () => {
    service.getTenants().subscribe(tenants => expect(tenants).toEqual([]));

    http.expectOne('/api/v1/platform/licenses/tenants').flush([]);
  });

  it('requests a server-filtered workspace page', () => {
    service.getTenantsPage(2, 10, 'northwind').subscribe(result => {
      expect(result.totalCount).toBe(1);
      expect(result.items).toEqual([]);
    });

    const request = http.expectOne(request =>
      request.url === '/api/v1/platform/licenses/tenants/page' &&
      request.params.get('page') === '2' &&
      request.params.get('pageSize') === '10' &&
      request.params.get('search') === 'northwind');
    expect(request.request.method).toBe('GET');
    request.flush({ items: [], page: 2, pageSize: 10, totalCount: 1, totalPages: 1 });
  });

  it('sends assignment limits and term to the selected workspace endpoint', () => {
    const request: AssignLicenseRequest = {
      planCode: 'STARTER',
      term: 'Annual',
      expiresAt: null,
      companyLimitOverride: 4,
      activeMemberLimitOverride: null,
      suspended: false,
    };
    service.assignLicense(27, request).subscribe();

    const requestSent = http.expectOne('/api/v1/platform/licenses/tenants/27');
    expect(requestSent.request.method).toBe('PUT');
    expect(requestSent.request.body).toEqual(request);
    requestSent.flush({});
  });
});
