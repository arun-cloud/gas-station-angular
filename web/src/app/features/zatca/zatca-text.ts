import { TranslationKey } from '../../core/i18n/en';
import { ZatcaCheckCode, ZatcaCheckStatus } from '../../core/api/models';

/** Name of a ZATCA check. */
export function zatcaCheckKey(code: string): TranslationKey {
  const keys: Record<ZatcaCheckCode, TranslationKey> = {
    sellerVat: 'zatca.check.sellerVat', sellerArabicName: 'zatca.check.sellerArabicName', sellerAddress: 'zatca.check.sellerAddress',
    sellerCr: 'zatca.check.sellerCr', sequence: 'zatca.check.sequence', chain: 'zatca.check.chain', unchained: 'zatca.check.unchained',
    totals: 'zatca.check.totals', buyerVat: 'zatca.check.buyerVat', voidReason: 'zatca.check.voidReason',
  };
  return keys[code as ZatcaCheckCode] ?? 'zatca.check.unknown';
}

/** What the check means and, when it fails, what to do about it. */
export function zatcaHelpKey(code: ZatcaCheckCode, status: ZatcaCheckStatus): TranslationKey {
  const pass: Record<ZatcaCheckCode, TranslationKey> = {
    sellerVat: 'zatca.ok.sellerVat', sellerArabicName: 'zatca.ok.sellerArabicName', sellerAddress: 'zatca.ok.sellerAddress',
    sellerCr: 'zatca.ok.sellerCr', sequence: 'zatca.ok.sequence', chain: 'zatca.ok.chain', unchained: 'zatca.ok.unchained',
    totals: 'zatca.ok.totals', buyerVat: 'zatca.ok.buyerVat', voidReason: 'zatca.ok.voidReason',
  };
  const fix: Record<ZatcaCheckCode, TranslationKey> = {
    sellerVat: 'zatca.fix.sellerVat', sellerArabicName: 'zatca.fix.sellerArabicName', sellerAddress: 'zatca.fix.sellerAddress',
    sellerCr: 'zatca.fix.sellerCr', sequence: 'zatca.fix.sequence', chain: 'zatca.fix.chain', unchained: 'zatca.fix.unchained',
    totals: 'zatca.fix.totals', buyerVat: 'zatca.fix.buyerVat', voidReason: 'zatca.fix.voidReason',
  };
  return status === 'Pass' ? pass[code] : fix[code];
}

export function zatcaStatusKey(s: ZatcaCheckStatus): TranslationKey {
  const keys: Record<ZatcaCheckStatus, TranslationKey> = {
    Pass: 'zatca.status.Pass', Info: 'zatca.status.Info', Warning: 'zatca.status.Warning', Fail: 'zatca.status.Fail',
  };
  return keys[s];
}

export function zatcaStatusClass(s: ZatcaCheckStatus): string {
  return s === 'Pass' ? 'status--go' : s === 'Fail' ? 'status--halt' : s === 'Warning' ? 'status--wait' : '';
}
