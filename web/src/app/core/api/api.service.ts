import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { APP_CONFIG } from './app-config';
import { ApiProblem } from './models';

type QueryValue = string | number | boolean | null | undefined;

/** Thin typed wrapper over HttpClient that prefixes the configured API base URL. */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly base = inject(APP_CONFIG).apiBaseUrl;

  get<T>(path: string, query?: Record<string, QueryValue>): Observable<T> {
    return this.http.get<T>(this.url(path), { params: toParams(query) });
  }
  /** A file such as a PDF; the sign-in token goes with it, which a plain link could not do. */
  getFile(path: string, query?: Record<string, QueryValue>): Observable<Blob> {
    return this.http.get(this.url(path), { params: toParams(query), responseType: 'blob' });
  }
  post<T>(path: string, body: unknown): Observable<T> {
    return this.http.post<T>(this.url(path), body);
  }
  put<T>(path: string, body: unknown): Observable<T> {
    return this.http.put<T>(this.url(path), body);
  }
  delete<T>(path: string): Observable<T> {
    return this.http.delete<T>(this.url(path));
  }

  url(path: string): string {
    return `${this.base}${path}`;
  }
}

function toParams(query?: Record<string, QueryValue>): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(query ?? {})) {
    if (value !== null && value !== undefined && value !== '') params = params.set(key, String(value));
  }
  return params;
}

/** Turns any HTTP failure into the API's problem shape so screens can show one kind of error. */
export function toProblem(error: unknown): ApiProblem {
  if (error instanceof HttpErrorResponse) {
    const body = error.error as Partial<ApiProblem> | null;
    if (body && typeof body === 'object' && typeof body.title === 'string') {
      return { status: error.status, title: body.title, code: body.code, errors: body.errors };
    }
    if (error.status === 0) return { status: 0, title: 'network', code: 'network' };
    return { status: error.status, title: error.statusText || 'error', code: 'http' };
  }
  return { status: 0, title: 'error', code: 'unknown' };
}
