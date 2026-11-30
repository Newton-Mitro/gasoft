import { HttpClient } from '@angular/common/http';
import { Injectable, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';

export interface Workspace {
  tenantId: number;
  name: string;
}

export interface Session {
  accessToken: string;
  tenantId: number;
  companyId: number;
  workspaceSlug: string;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly tokenKey = 'gasoft.accessToken';
  private readonly companyKey = 'gasoft.companyId';
  private readonly tenantKey = 'gasoft.tenantId';
  readonly token = signal(localStorage.getItem(this.tokenKey));
  readonly companyId = signal(readId(this.companyKey));
  readonly tenantId = signal(readId(this.tenantKey));

  constructor(private readonly http: HttpClient) {}

  getWorkspaces(email: string, password: string): Observable<Workspace[]> {
    return this.http.post<Workspace[]>('/api/v1/auth/workspaces', { email, password });
  }

  signIn(email: string, password: string, tenantId: number): Observable<Session> {
    return this.http.post<Session>('/api/v1/auth/token', { email, password, tenantId }).pipe(
      tap(session => this.save(session)),
    );
  }

  setCompany(companyId: number): void {
    localStorage.setItem(this.companyKey, String(companyId));
    this.companyId.set(companyId);
  }

  logout(): void {
    for (const key of [this.tokenKey, this.companyKey, this.tenantKey, 'gasoft.workspaceSlug']) {
      localStorage.removeItem(key);
    }
    this.token.set(null);
    this.companyId.set(null);
    this.tenantId.set(null);
  }

  private save(session: Session): void {
    localStorage.setItem(this.tokenKey, session.accessToken);
    localStorage.setItem(this.companyKey, String(session.companyId));
    localStorage.setItem(this.tenantKey, String(session.tenantId));
    localStorage.setItem('gasoft.workspaceSlug', session.workspaceSlug);
    this.token.set(session.accessToken);
    this.companyId.set(session.companyId);
    this.tenantId.set(session.tenantId);
  }
}

function readId(key: string): number | null {
  const value = Number(localStorage.getItem(key));
  return Number.isSafeInteger(value) && value > 0 ? value : null;
}
