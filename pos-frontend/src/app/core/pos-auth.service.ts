import { Injectable, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, tap } from 'rxjs';

export interface PosWorkspace {
  tenantId: number;
  name: string;
}

interface PosLoginResult {
  accessToken: string;
  tenantId: number;
  companyId: number;
  workspaceSlug: string;
}

@Injectable({ providedIn: 'root' })
export class PosAuthService {
  private readonly tokenKey = 'gasoft.accessToken';
  private readonly companyKey = 'gasoft.companyId';
  private readonly tenantKey = 'gasoft.tenantId';
  private readonly slugKey = 'gasoft.workspaceSlug';
  readonly token = signal(localStorage.getItem(this.tokenKey));
  readonly companyId = signal(readId(this.companyKey));
  readonly tenantId = signal(readId(this.tenantKey));

  constructor(private readonly http: HttpClient) {}

  getWorkspaces(email: string, password: string): Observable<PosWorkspace[]> {
    return this.http.post<PosWorkspace[]>('/api/v1/auth/workspaces', { email, password });
  }

  signIn(email: string, password: string, tenantId: number): Observable<PosLoginResult> {
    return this.http.post<PosLoginResult>('/api/v1/auth/token', { email, password, tenantId }).pipe(
      tap(result => {
        localStorage.setItem(this.tokenKey, result.accessToken);
        localStorage.setItem(this.companyKey, String(result.companyId));
        localStorage.setItem(this.tenantKey, String(result.tenantId));
        localStorage.setItem(this.slugKey, result.workspaceSlug);
        this.token.set(result.accessToken);
        this.companyId.set(result.companyId);
        this.tenantId.set(result.tenantId);
      }),
    );
  }

  isAdministrator(): boolean {
    const token = this.token();
    if (!token) return false;
    try {
      const payloadPart = token.split('.')[1];
      if (!payloadPart) return false;
      const base64 = payloadPart.replace(/-/g, '+').replace(/_/g, '/');
      const payload = JSON.parse(atob(base64.padEnd(Math.ceil(base64.length / 4) * 4, '='))) as Record<string, unknown>;
      const role = payload['role'] ?? payload['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'];
      return role === 'Owner' || role === 'Admin' ||
        Array.isArray(role) && role.some(value => value === 'Owner' || value === 'Admin');
    } catch {
      return false;
    }
  }

  logout(): void {
    for (const key of [this.tokenKey, this.companyKey, this.tenantKey, this.slugKey]) {
      localStorage.removeItem(key);
    }
    this.token.set(null);
    this.companyId.set(null);
    this.tenantId.set(null);
  }
}

function readId(key: string): number | null {
  const value = Number(localStorage.getItem(key));
  return Number.isSafeInteger(value) && value > 0 ? value : null;
}
