import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../core/i18n/i18n.service';

@Component({
  selector: 'app-not-found',
  imports: [RouterLink, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>{{ 'notFound.title' | t }}</h1>
    <p class="b">{{ 'notFound.body' | t }}</p>
    <a class="btn" routerLink="/">{{ 'notFound.home' | t }}</a>
  `,
  styles: `.b { margin-block: var(--s-3) var(--s-5); color: var(--asphalt-muted); }`,
})
export class NotFound {}

@Component({
  selector: 'app-forbidden',
  imports: [RouterLink, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>{{ 'errors.forbidden' | t }}</h1>
    <p class="b"><a class="btn" routerLink="/">{{ 'notFound.home' | t }}</a></p>
  `,
  styles: `.b { margin-block-start: var(--s-5); }`,
})
export class Forbidden {}
