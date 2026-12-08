import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, catchError, finalize, firstValueFrom, map, of, shareReplay, tap, throwError } from 'rxjs';
import { ApiService } from '../api/api.service';
import { AuthResponse, CurrentUser, UserRole } from '../api/models';

const REFRESH_KEY = 'gs.refresh';

/**
 * Holds the session. The short-lived access token stays in memory only;
 * the refresh token is kept in localStorage so a reload keeps the user signed in.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  private accessToken: string | null = null;
  private refreshInFlight: Observable<string> | null = null;

  readonly user = signal<CurrentUser | null>(null);
  readonly isSignedIn = computed(() => this.user() !== null);
  readonly role = computed(() => this.user()?.role ?? null);
  readonly isAdmin = computed(() => this.role() === 'Admin');
  readonly isManagerOrAdmin = computed(() => this.role() === 'Admin' || this.role() === 'Manager');

  get token(): string | null {
    return this.accessToken;
  }

  hasRole(roles: readonly UserRole[]): boolean {
    const role = this.role();
    return role !== null && roles.includes(role);
  }

  login(email: string, password: string): Observable<CurrentUser> {
    return this.api.post<AuthResponse>('/api/auth/login', { email, password }).pipe(
      tap((res) => this.accept(res)),
      map((res) => res.user),
    );
  }

  register(body: { fullName: string; email: string; password: string; phoneNumber: string | null }): Observable<CurrentUser> {
    return this.api.post<CurrentUser>('/api/auth/register', body);
  }

  /** Restores a session after a page reload. Resolves false when there is none. */
  async restore(): Promise<boolean> {
    if (!localStorage.getItem(REFRESH_KEY)) return false;
    try {
      await firstValueFrom(this.refresh());
      return true;
    } catch {
      return false;
    }
  }

  /** One refresh at a time; concurrent 401s share the same request. */
  refresh(): Observable<string> {
    const stored = localStorage.getItem(REFRESH_KEY);
    if (!stored) return throwError(() => new Error('No refresh token'));
    this.refreshInFlight ??= this.api.post<AuthResponse>('/api/auth/refresh', { refreshToken: stored }).pipe(
      tap((res) => this.accept(res)),
      map((res) => res.accessToken),
      catchError((err: unknown) => {
        this.clear();
        return throwError(() => err);
      }),
      finalize(() => (this.refreshInFlight = null)),
      shareReplay(1),
    );
    return this.refreshInFlight;
  }

  reloadUser(): Observable<CurrentUser | null> {
    return this.api.get<CurrentUser>('/api/auth/me').pipe(
      tap((u) => this.user.set(u)),
      catchError(() => of(null)),
    );
  }

  logout(): void {
    const stored = localStorage.getItem(REFRESH_KEY);
    if (stored) this.api.post<void>('/api/auth/logout', { refreshToken: stored }).subscribe({ error: () => undefined });
    this.clear();
    void this.router.navigate(['/login']);
  }

  /** Called by the interceptor when a refresh fails mid-session. */
  expire(): void {
    this.clear();
    void this.router.navigate(['/login'], { queryParams: { returnUrl: this.router.url } });
  }

  private accept(res: AuthResponse): void {
    this.accessToken = res.accessToken;
    localStorage.setItem(REFRESH_KEY, res.refreshToken);
    this.user.set(res.user);
  }

  private clear(): void {
    this.accessToken = null;
    localStorage.removeItem(REFRESH_KEY);
    this.user.set(null);
  }
}
