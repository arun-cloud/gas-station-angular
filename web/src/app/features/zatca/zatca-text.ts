import { TranslationKey } from '../../core/i18n/en';
import { ZatcaCheckCode, ZatcaCheckStatus, ZatcaDeviceStatus, ZatcaDocumentStatus, ZatcaMissing } from '../../core/api/models';

/** Name of a ZATCA check. */
export function zatcaCheckKey(code: string): TranslationKey {
  const keys: Record<ZatcaCheckCode, TranslationKey> = {
    sellerVat: 'zatca.check.sellerVat', sellerArabicName: 'zatca.check.sellerArabicName', sellerAddress: 'zatca.check.sellerAddress',
    sellerCr: 'zatca.check.sellerCr', sequence: 'zatca.check.sequence', chain: 'zatca.check.chain', unchained: 'zatca.check.unchained',
    totals: 'zatca.check.totals', buyerVat: 'zatca.check.buyerVat', voidReason: 'zatca.check.voidReason',
    nationalAddress: 'zatca.check.nationalAddress', onboarding: 'zatca.check.onboarding', notSigned: 'zatca.check.notSigned',
    pending: 'zatca.check.pending', rejected: 'zatca.check.rejected', warnings: 'zatca.check.warnings',
  };
  return keys[code as ZatcaCheckCode] ?? 'zatca.check.unknown';
}

/** What the check means and, when it fails, what to do about it. */
export function zatcaHelpKey(code: ZatcaCheckCode, status: ZatcaCheckStatus): TranslationKey {
  const pass: Record<ZatcaCheckCode, TranslationKey> = {
    sellerVat: 'zatca.ok.sellerVat', sellerArabicName: 'zatca.ok.sellerArabicName', sellerAddress: 'zatca.ok.sellerAddress',
    sellerCr: 'zatca.ok.sellerCr', sequence: 'zatca.ok.sequence', chain: 'zatca.ok.chain', unchained: 'zatca.ok.unchained',
    totals: 'zatca.ok.totals', buyerVat: 'zatca.ok.buyerVat', voidReason: 'zatca.ok.voidReason',
    nationalAddress: 'zatca.ok.nationalAddress', onboarding: 'zatca.ok.onboarding', notSigned: 'zatca.ok.notSigned',
    pending: 'zatca.ok.pending', rejected: 'zatca.ok.rejected', warnings: 'zatca.ok.warnings',
  };
  const fix: Record<ZatcaCheckCode, TranslationKey> = {
    sellerVat: 'zatca.fix.sellerVat', sellerArabicName: 'zatca.fix.sellerArabicName', sellerAddress: 'zatca.fix.sellerAddress',
    sellerCr: 'zatca.fix.sellerCr', sequence: 'zatca.fix.sequence', chain: 'zatca.fix.chain', unchained: 'zatca.fix.unchained',
    totals: 'zatca.fix.totals', buyerVat: 'zatca.fix.buyerVat', voidReason: 'zatca.fix.voidReason',
    nationalAddress: 'zatca.fix.nationalAddress', onboarding: 'zatca.fix.onboarding', notSigned: 'zatca.fix.notSigned',
    pending: 'zatca.fix.pending', rejected: 'zatca.fix.rejected', warnings: 'zatca.fix.warnings',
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

export function zatcaDocStatusKey(s: ZatcaDocumentStatus): TranslationKey {
  const keys: Record<ZatcaDocumentStatus, TranslationKey> = {
    Pending: 'zatca.doc.Pending', Reported: 'zatca.doc.Reported', Cleared: 'zatca.doc.Cleared',
    AcceptedWithWarnings: 'zatca.doc.AcceptedWithWarnings', Rejected: 'zatca.doc.Rejected',
  };
  return keys[s];
}

export function zatcaDocStatusClass(s: ZatcaDocumentStatus): string {
  return s === 'Reported' || s === 'Cleared' ? 'status--go' : s === 'Rejected' ? 'status--halt' : 'status--wait';
}

export function zatcaDeviceStatusKey(s: ZatcaDeviceStatus | 'None'): TranslationKey {
  const keys: Record<ZatcaDeviceStatus | 'None', TranslationKey> = {
    None: 'zatca.unit.None', CsrCreated: 'zatca.unit.CsrCreated', ComplianceIssued: 'zatca.unit.ComplianceIssued',
    CompliancePassed: 'zatca.unit.CompliancePassed', Active: 'zatca.unit.Active', Retired: 'zatca.unit.Retired',
  };
  return keys[s];
}

export function zatcaMissingKey(m: ZatcaMissing): TranslationKey {
  const keys: Record<ZatcaMissing, TranslationKey> = {
    sellerVat: 'zatca.missing.sellerVat', sellerCr: 'zatca.missing.sellerCr', sellerArabicName: 'zatca.missing.sellerArabicName',
    street: 'zatca.missing.street', city: 'zatca.missing.city', buildingNumber: 'zatca.missing.buildingNumber',
    district: 'zatca.missing.district', postalCode: 'zatca.missing.postalCode',
  };
  return keys[m];
}
