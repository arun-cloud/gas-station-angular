import { DestroyRef, Signal, computed, effect, inject, signal, untracked } from '@angular/core';
import { Observable, Subscription } from 'rxjs';
import { toProblem } from '../../core/api/api.service';
import { ApiProblem } from '../../core/api/models';

export type LoadStatus = 'loading' | 'ready' | 'error';

export interface Loadable<T> {
  status: Signal<LoadStatus>;
  value: Signal<T | null>;
  error: Signal<ApiProblem | null>;
  reload(): void;
  set(value: T): void;
}

/**
 * Wraps a request so a screen can render loading, error and ready states from signals.
 * Must be created in an injection context (a field initialiser).
 */
export function loadable<T>(source: () => Observable<T>): Loadable<T> {
  const status = signal<LoadStatus>('loading');
  const value = signal<T | null>(null);
  const error = signal<ApiProblem | null>(null);
  let sub: Subscription | undefined;

  const reload = () => {
    sub?.unsubscribe();
    status.set('loading');
    error.set(null);
    sub = source().subscribe({
      next: (v) => {
        value.set(v);
        status.set('ready');
      },
      error: (e: unknown) => {
        error.set(toProblem(e));
        status.set('error');
      },
    });
  };

  inject(DestroyRef).onDestroy(() => sub?.unsubscribe());
  reload();
  return {
    status: status.asReadonly(),
    value: value.asReadonly(),
    error: error.asReadonly(),
    reload,
    set: (v: T) => {
      value.set(v);
      status.set('ready');
    },
  };
}

export function isEmpty<T>(l: Loadable<T[]>): Signal<boolean> {
  return computed(() => l.status() === 'ready' && (l.value()?.length ?? 0) === 0);
}

/**
 * Like loadable(), but reloads whenever key() changes (e.g. the selected branch).
 * While key() is null nothing loads and status stays 'loading'.
 */
export function loadableFor<K, T>(key: () => K | null, source: (k: K) => Observable<T>): Loadable<T> {
  const status = signal<LoadStatus>('loading');
  const value = signal<T | null>(null);
  const error = signal<ApiProblem | null>(null);
  let sub: Subscription | undefined;

  const run = (k: K | null) => {
    sub?.unsubscribe();
    if (k === null) return;
    status.set('loading');
    error.set(null);
    sub = source(k).subscribe({
      next: (v) => {
        value.set(v);
        status.set('ready');
      },
      error: (e: unknown) => {
        error.set(toProblem(e));
        status.set('error');
      },
    });
  };

  effect(() => {
    const k = key();
    untracked(() => run(k));
  });
  inject(DestroyRef).onDestroy(() => sub?.unsubscribe());

  return {
    status: status.asReadonly(),
    value: value.asReadonly(),
    error: error.asReadonly(),
    reload: () => run(untracked(key)),
    set: (v: T) => {
      value.set(v);
      status.set('ready');
    },
  };
}
