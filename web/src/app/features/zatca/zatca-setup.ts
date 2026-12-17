import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { toProblem } from '../../core/api/api.service';
import { ZatcaBranchUnit, ZatcaDevice, ZatcaDeviceStatus, ZatcaMissing } from '../../core/api/models';
import { FORMAT_PIPES } from '../../core/format/format';
import { TranslationKey } from '../../core/i18n/en';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { loadable } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { ZatcaApi } from './zatca-api';
import { zatcaDeviceStatusKey, zatcaMissingKey } from './zatca-text';

type Step = 'key' | 'ccsid' | 'checks' | 'pcsid';
const STEPS: readonly Step[] = ['key', 'ccsid', 'checks', 'pcsid'];
const DONE: Record<ZatcaDeviceStatus | 'None', number> = {
  None: 0, Retired: 0, CsrCreated: 1, ComplianceIssued: 2, CompliancePassed: 3, Active: 4,
};
const SELLER_MISSING: readonly ZatcaMissing[] = ['sellerVat', 'sellerCr', 'sellerArabicName'];
const OTP = /^[0-9]{6}$/;

/**
 * Admin screen for ZATCA phase 2 onboarding: one e-invoicing unit per branch, taken from a key pair to an active
 * production certificate with the OTP from the Fatoora portal. Keys and certificates stay on the server.
 */
@Component({
  selector: 'app-zatca-setup',
  imports: [TranslatePipe, PageHeader, StateView, RouterLink, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './zatca-setup.html',
  styleUrls: ['../insights/insights.scss', './zatca-setup.scss'],
})
export class ZatcaSetupPage {
  private readonly api = inject(ZatcaApi);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);

  protected readonly steps = STEPS;
  protected readonly setup = loadable(() => this.api.setup());
  /** Branch being worked on, so its buttons show progress and others stay usable. */
  protected readonly busy = signal<string | null>(null);
  protected readonly otp = signal<Record<string, string>>({});
  protected readonly renewing = signal<string | null>(null);

  protected status(u: ZatcaBranchUnit): ZatcaDeviceStatus | 'None' { return u.device?.status ?? 'None'; }
  protected statusKey(u: ZatcaBranchUnit): TranslationKey { return zatcaDeviceStatusKey(this.status(u)); }
  protected statusClass(u: ZatcaBranchUnit): string {
    const s = this.status(u);
    return 'status ' + (s === 'Active' ? 'status--go' : s === 'None' || s === 'Retired' ? '' : 'status--wait');
  }
  protected missingKey(m: ZatcaMissing): TranslationKey { return zatcaMissingKey(m); }
  protected missingLink(m: ZatcaMissing): string { return SELLER_MISSING.includes(m) ? '/settings/company' : '/branches'; }
  protected stepKey(s: Step): TranslationKey {
    const keys: Record<Step, TranslationKey> = {
      key: 'zatcaSetup.step.key', ccsid: 'zatcaSetup.step.ccsid', checks: 'zatcaSetup.step.checks', pcsid: 'zatcaSetup.step.pcsid',
    };
    return keys[s];
  }
  protected stepState(u: ZatcaBranchUnit, i: number): 'done' | 'next' | 'todo' {
    const done = DONE[this.status(u)];
    return i < done ? 'done' : i === done ? 'next' : 'todo';
  }

  protected stepStateKey(u: ZatcaBranchUnit, i: number): TranslationKey {
    const keys = { done: 'zatcaSetup.stepState.done', next: 'zatcaSetup.stepState.next', todo: 'zatcaSetup.stepState.todo' } as const;
    return keys[this.stepState(u, i)];
  }

  /** A unit can be started when there is none, or only a retired one. */
  protected canStart(u: ZatcaBranchUnit): boolean { return !u.device || u.device.status === 'Retired'; }
  protected inProgress(u: ZatcaBranchUnit): boolean { return !!u.device && u.device.status !== 'Active' && u.device.status !== 'Retired'; }
  /** The OTP is only used for the compliance certificate; later steps resume without it. */
  protected needsOtp(d: ZatcaDevice): boolean { return d.status === 'CsrCreated'; }
  protected expiringSoon(d: ZatcaDevice): boolean {
    return !!d.certificateExpiresAt && new Date(d.certificateExpiresAt).getTime() - Date.now() < 30 * 86_400_000;
  }

  protected otpOf(branchId: string): string { return this.otp()[branchId] ?? ''; }
  protected setOtp(branchId: string, v: string): void { this.otp.update((o) => ({ ...o, [branchId]: v.replace(/\D/g, '').slice(0, 6) })); }
  protected otpValid(branchId: string): boolean { return OTP.test(this.otpOf(branchId)); }

  protected start(u: ZatcaBranchUnit): void {
    this.run(u, () => this.api.start(u.branchId), 'zatcaSetup.started');
  }
  protected onboard(u: ZatcaBranchUnit): void {
    const d = u.device;
    if (!d) return;
    const otp = this.needsOtp(d) ? this.otpOf(u.branchId) : '000000';
    if (this.needsOtp(d) && !OTP.test(otp)) return;
    this.run(u, () => this.api.onboard(d.id, otp), 'zatcaSetup.onboarded');
  }
  protected renew(u: ZatcaBranchUnit): void {
    const d = u.device;
    if (!d || !this.otpValid(u.branchId)) return;
    this.run(u, () => this.api.renew(d.id, this.otpOf(u.branchId)), 'zatcaSetup.renewed', () => this.renewing.set(null));
  }
  protected retire(u: ZatcaBranchUnit): void {
    const d = u.device;
    if (!d || !globalThis.confirm(this.i18n.t('zatcaSetup.retireConfirm', { branch: u.branchCode }))) return;
    this.run(u, () => this.api.retire(d.id), 'zatcaSetup.retired');
  }

  private run(u: ZatcaBranchUnit, call: () => ReturnType<ZatcaApi['start']>, done: TranslationKey, after?: () => void): void {
    this.busy.set(u.branchId);
    call().subscribe({
      next: (device) => {
        this.busy.set(null);
        this.patch(u.branchId, device);
        this.otp.update((o) => ({ ...o, [u.branchId]: '' }));
        after?.();
        this.toast.show(this.i18n.t(done));
      },
      error: (e: unknown) => {
        this.busy.set(null);
        this.toast.show(toProblem(e).title);
        this.setup.reload();
      },
    });
  }

  private patch(branchId: string, device: ZatcaDevice): void {
    const s = this.setup.value();
    if (s) this.setup.set({ ...s, branches: s.branches.map((b) => (b.branchId === branchId ? { ...b, device } : b)) });
  }
}
