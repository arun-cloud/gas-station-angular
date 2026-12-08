import { ChangeDetectionStrategy, Component, effect, input, signal } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { inject } from '@angular/core';
import QRCode from 'qrcode';

/** Renders a QR code as inline SVG (crisp on thermal printers and screens). */
@Component({
  selector: 'app-qr-code',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<div class="qr" role="img" [attr.aria-label]="label()" [innerHTML]="svg()"></div>`,
  styles: `:host { display: block; } .qr { inline-size: 100%; line-height: 0; } .qr ::ng-deep svg { inline-size: 100%; block-size: auto; }`,
})
export class QrCode {
  readonly value = input.required<string>();
  readonly label = input<string>('QR code');
  private readonly sanitizer = inject(DomSanitizer);
  protected readonly svg = signal<SafeHtml>('');

  constructor() {
    effect(() => {
      const v = this.value();
      QRCode.toString(v, { type: 'svg', errorCorrectionLevel: 'M', margin: 1, color: { dark: '#000000', light: '#ffffff' } })
        // The SVG comes from the qrcode library, not from user input.
        .then((s) => this.svg.set(this.sanitizer.bypassSecurityTrustHtml(s)))
        .catch(() => this.svg.set(''));
    });
  }
}
