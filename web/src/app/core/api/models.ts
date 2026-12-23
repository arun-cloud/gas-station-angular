/** Shapes returned by the C# API. Keep in sync with GasStation.Application contracts. */

export type UserRole = 'Cashier' | 'Manager' | 'Admin';
export type UserStatus = 'Pending' | 'Active' | 'Disabled';

export interface BranchSummary {
  id: string;
  code: string;
  name: string;
  nameAr: string | null;
}

export interface CurrentUser {
  id: string;
  fullName: string;
  email: string;
  role: UserRole;
  status: UserStatus;
  branches: BranchSummary[];
}

export interface AuthResponse {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
  user: CurrentUser;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface UserListItem {
  id: string;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  role: UserRole;
  status: UserStatus;
  branches: BranchSummary[];
  createdAt: string;
}

/** EverySale: each sale at the till. ShiftTotals: sales come from the pump meters when a shift closes. */
export type SalesEntryMode = 'EverySale' | 'ShiftTotals';

export interface Branch {
  id: string;
  code: string;
  name: string;
  nameAr: string | null;
  address: string | null;
  city: string | null;
  phone: string | null;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
  /** Saudi national address parts used on ZATCA phase 2 invoices. */
  buildingNumber: string | null;
  district: string | null;
  postalCode: string | null;
  salesEntry: SalesEntryMode;
}

export interface SaveBranch {
  code: string;
  name: string;
  nameAr: string | null;
  address: string | null;
  city: string | null;
  phone: string | null;
  buildingNumber: string | null;
  district: string | null;
  postalCode: string | null;
  salesEntry: SalesEntryMode;
}

export interface Company {
  id: string;
  name: string;
  nameAr: string | null;
  vatNumber: string;
  commercialRegistration: string | null;
  address: string | null;
  city: string | null;
  phone: string | null;
  email: string | null;
  updatedAt: string;
}

export type UpdateCompany = Omit<Company, 'id' | 'updatedAt'>;

export interface CompanySettings {
  vatRate: number;
  pricesIncludeVat: boolean;
  currency: string;
  defaultLanguage: 'ar' | 'en';
  timeZone: string;
  businessDayCutoff: string;
  dateFormat: string;
  moneyDecimals: number;
  volumeDecimals: number;
  calibrationTolerancePercent: number;
  calibrationIntervalDays: number;
  requireOpenShiftForSales: boolean;
  cashVarianceTolerance: number;
  wetStockTolerancePercent: number;
  updatedAt: string;
}

export type UpdateCompanySettings = Omit<CompanySettings, 'updatedAt'>;

export interface ReferenceValue {
  id: string;
  categoryId: string;
  code: string;
  name: string;
  nameAr: string | null;
  sortOrder: number;
  isActive: boolean;
}

export interface ReferenceCategory {
  id: string;
  code: string;
  name: string;
  nameAr: string | null;
  description: string | null;
  isSystem: boolean;
  isActive: boolean;
  values: ReferenceValue[];
}

/** RFC 7807 body produced by the API for every error. */
export interface ApiProblem {
  status: number;
  title: string;
  code?: string;
  errors?: Record<string, string[]>;
}

// ---------- Phase 2: equipment, prices, calibration ----------

export interface FuelProduct {
  id: string;
  code: string;
  name: string;
  nameAr: string | null;
  colorHex: string;
  sortOrder: number;
  isActive: boolean;
}

export interface Tank {
  id: string;
  branchId: string;
  number: number;
  fuelProduct: FuelProduct;
  capacity: number;
  minLevel: number;
  currentLevel: number;
  fillPercent: number;
  isLow: boolean;
  isActive: boolean;
  updatedAt: string;
}

export type DispenserStatus = 'Idle' | 'InUse' | 'Maintenance' | 'Offline';

export interface Nozzle {
  id: string;
  dispenserId: string;
  number: number;
  tankId: string;
  tankNumber: number;
  fuelProduct: FuelProduct;
  totalizerReading: number;
  isActive: boolean;
}

export interface Dispenser {
  id: string;
  branchId: string;
  number: number;
  model: string | null;
  serialNumber: string | null;
  status: DispenserStatus;
  isActive: boolean;
  nozzles: Nozzle[];
}

export interface FuelPrice {
  id: string;
  branchId: string;
  fuelProductId: string;
  pricePerLitre: number;
  effectiveFrom: string;
  note: string | null;
  isScheduled: boolean;
  createdAt: string;
}

export interface PriceBoardRow {
  fuelProduct: FuelProduct;
  current: FuelPrice | null;
  next: FuelPrice | null;
}

export type CalibrationResult = 'Pass' | 'Fail';
export type CalibrationDueState = 'Never' | 'Overdue' | 'DueSoon' | 'Ok';

export interface Calibration {
  id: string;
  nozzleId: string;
  dispenserNumber: number;
  nozzleNumber: number;
  fuelProduct: FuelProduct;
  calibratedAt: string;
  meterVolume: number;
  measuredVolume: number;
  variancePercent: number;
  tolerancePercent: number;
  result: CalibrationResult;
  performedBy: string | null;
  certificateNumber: string | null;
  nextDueOn: string | null;
  notes: string | null;
}

export interface CalibrationDue {
  nozzleId: string;
  dispenserNumber: number;
  nozzleNumber: number;
  fuelProduct: FuelProduct;
  lastCalibratedAt: string | null;
  lastResult: CalibrationResult | null;
  nextDueOn: string | null;
  state: CalibrationDueState;
}

// ---------- Phase 3: sales and invoices ----------

export type InvoiceStatus = 'Completed' | 'Voided';
export type InvoiceKind = 'Simplified' | 'Standard';

export interface SaleLineRequest {
  nozzleId: string;
  quantity: number | null;
  amount: number | null;
}

export interface SalePaymentRequest {
  method: string;
  amount: number;
  reference: string | null;
}

export interface CreateSale {
  branchId: string;
  clientReference: string;
  lines: SaleLineRequest[];
  payments: SalePaymentRequest[];
  customerName: string | null;
  customerVatNumber: string | null;
  customerAddress: BuyerAddress | null;
}

/** Buyer national address on a tax invoice; required once ZATCA phase 2 is on for the branch. */
export interface BuyerAddress {
  street: string | null;
  buildingNumber: string | null;
  district: string | null;
  city: string | null;
  postalCode: string | null;
}

export interface SaleLine {
  lineNo: number;
  nozzleId: string;
  dispenserNumber: number;
  nozzleNumber: number;
  fuelProductId: string;
  fuelCode: string;
  description: string;
  quantity: number;
  unitPrice: number;
  netAmount: number;
  vatAmount: number;
  lineTotal: number;
}

export interface SalePayment {
  method: string;
  amount: number;
  reference: string | null;
}

export interface Seller {
  name: string;
  nameAr: string | null;
  vatNumber: string;
  address: string | null;
  branchName: string;
  branchNameAr: string | null;
}

export interface Sale {
  id: string;
  branchId: string;
  branchCode: string;
  number: string;
  issuedAt: string;
  businessDay: string;
  kind: InvoiceKind;
  status: InvoiceStatus;
  cashierId: string;
  cashierName: string;
  customerName: string | null;
  customerVatNumber: string | null;
  vatRate: number;
  pricesIncludeVat: boolean;
  netTotal: number;
  vatTotal: number;
  grandTotal: number;
  voidedAt: string | null;
  voidReason: string | null;
  lines: SaleLine[];
  payments: SalePayment[];
  seller: Seller;
  /** Phase 1 QR (five fields). Replaced on the printed invoice by eInvoice.qrCode when phase 2 signed the sale. */
  qrCode: string;
  customerAddress: BuyerAddress | null;
  eInvoice: SaleEInvoice | null;
}

export interface SaleEInvoice {
  documentId: string;
  status: ZatcaDocumentStatus;
  icv: number;
  uuid: string;
  qrCode: string | null;
  creditNoteId: string | null;
  creditNoteStatus: ZatcaDocumentStatus | null;
}

export interface SaleListItem {
  id: string;
  number: string;
  issuedAt: string;
  businessDay: string;
  kind: InvoiceKind;
  status: InvoiceStatus;
  cashierName: string;
  fuels: string;
  litres: number;
  grandTotal: number;
  paymentMethods: string;
}

export interface SalesTotals {
  count: number;
  litres: number;
  net: number;
  vat: number;
  total: number;
}

export interface SalesSummary {
  from: string;
  to: string;
  totals: SalesTotals;
  byFuel: { fuelProductId: string; fuelCode: string; litres: number; total: number }[];
  byPayment: { method: string; amount: number }[];
  voided: number;
}

// ---------- Phase 4: shifts, cash, maintenance ----------

export type ShiftStatus = 'Open' | 'Closed';

export interface ShiftReading {
  nozzleId: string;
  dispenserNumber: number;
  nozzleNumber: number;
  fuelProduct: FuelProduct;
  openingReading: number;
  closingReading: number | null;
  testLitres: number;
  meterLitres: number | null;
  invoicedLitres: number;
  /** Price the meter litres are sold at; set only for shift-totals branches. */
  unitPrice: number | null;
}

export interface ShiftCash {
  openingFloat: number;
  cashSales: number;
  drops: number;
  expected: number;
  counted: number | null;
  variance: number | null;
}

export interface ShiftDrop {
  id: string;
  amount: number;
  occurredAt: string;
  reference: string | null;
  note: string | null;
  by: string;
}

export interface Shift {
  id: string;
  branchId: string;
  businessDay: string;
  number: number;
  status: ShiftStatus;
  openedAt: string;
  openedBy: string;
  closedAt: string | null;
  closedBy: string | null;
  openingNotes: string | null;
  closingNotes: string | null;
  readings: ShiftReading[];
  cash: ShiftCash;
  sales: SalesTotals;
  byPayment: { method: string; amount: number }[];
  drops: ShiftDrop[];
  varianceTolerance: number;
  salesEntry: SalesEntryMode;
  cardTotal: number | null;
  /** Card and transfer sales already on the till, included in the card machine total. */
  invoicedNonCash: number;
  /** Bank account the card total goes to at close, or null when it is entered by hand. */
  cardBankAccount: string | null;
}

export interface ShiftListItem {
  id: string;
  businessDay: string;
  number: number;
  status: ShiftStatus;
  openedAt: string;
  closedAt: string | null;
  openedBy: string;
  cashVariance: number | null;
}

export interface ClosingReading {
  nozzleId: string;
  closingReading: number | null;
  testLitres: number;
}

export type CashMovementKind =
  | 'FloatIssued' | 'Drop' | 'ShiftHandover' | 'BankDeposit' | 'Adjustment' | 'SupplierPayment' | 'Expense' | 'TransferOut' | 'TransferIn'
  | 'BankWithdrawal';

export interface CashMovement {
  id: string;
  kind: CashMovementKind;
  amount: number;
  occurredAt: string;
  shiftId: string | null;
  bankName: string | null;
  reference: string | null;
  note: string | null;
  by: string;
}

export interface Safe {
  balance: number;
  depositedThisMonth: number;
  movements: PagedResult<CashMovement>;
}

export type FaultSeverity = 'Low' | 'Medium' | 'High';
export type FaultStatus = 'Open' | 'InProgress' | 'Resolved';

export interface MaintenanceLog {
  id: string;
  branchId: string;
  dispenserId: string | null;
  dispenserNumber: number | null;
  tankId: string | null;
  tankNumber: number | null;
  title: string;
  description: string | null;
  severity: FaultSeverity;
  status: FaultStatus;
  pumpOutOfService: boolean;
  reportedAt: string;
  reportedBy: string;
  resolvedAt: string | null;
  resolution: string | null;
  vendor: string | null;
  cost: number | null;
}

// ---------- Phase 5: dips, deliveries, wet stock, reconciliation ----------

export interface TankDip {
  id: string;
  tankId: string;
  tankNumber: number;
  fuelProduct: FuelProduct;
  measuredAt: string;
  measuredLitres: number;
  dipHeightMm: number | null;
  waterLitres: number;
  bookLitres: number;
  variance: number;
  bookAdjusted: boolean;
  note: string | null;
  by: string;
}

export interface FuelDelivery {
  id: string;
  tankId: string;
  tankNumber: number;
  fuelProduct: FuelProduct;
  deliveredAt: string;
  deliveryNoteNumber: string;
  noteLitres: number;
  receivedLitres: number;
  shortLitres: number;
  truckPlate: string | null;
  driverName: string | null;
  supplierId: string | null;
  supplierName: string | null;
  purchaseOrderId: string | null;
  unitCost: number | null;
  note: string | null;
  by: string;
}

export type StockFlag = 'Ok' | 'Loss' | 'Gain';

export interface WetStockPeriod {
  tankId: string;
  tankNumber: number;
  fuelProduct: FuelProduct;
  from: string;
  to: string;
  openingLitres: number;
  deliveredLitres: number;
  soldLitres: number;
  expectedLitres: number;
  closingLitres: number;
  varianceLitres: number;
  variancePercent: number | null;
  waterLitres: number;
  flag: StockFlag;
}

export interface DayShift {
  id: string;
  number: number;
  status: ShiftStatus;
  expectedCash: number | null;
  countedCash: number | null;
  cashVariance: number | null;
  meterLitres: number;
  invoicedLitres: number;
}

export interface DayReconciliation {
  branchId: string;
  businessDay: string;
  isClosed: boolean;
  closedAt: string | null;
  closedBy: string | null;
  notes: string | null;
  sales: SalesSummary;
  shifts: DayShift[];
  meterLitres: number;
  invoicedLitres: number;
  unbilledLitres: number;
  expectedCash: number;
  countedCash: number;
  cashVariance: number;
  bankedAmount: number;
  deliveredLitres: number;
  deliveries: number;
  wetStock: WetStockPeriod[];
  blockers: string[];
  wetStockTolerancePercent: number;
}

export interface DayCloseListItem {
  businessDay: string;
  closedAt: string;
  closedBy: string;
  invoiceCount: number;
  salesTotal: number;
  cashVariance: number;
}

// ---------- Phase 6: suppliers, purchases, payables, expenses ----------

export interface Supplier {
  id: string;
  code: string;
  name: string;
  nameAr: string | null;
  vatNumber: string | null;
  contactName: string | null;
  phone: string | null;
  email: string | null;
  address: string | null;
  paymentTermsDays: number;
  isActive: boolean;
  outstanding: number;
  overdue: number;
}

export type PurchaseOrderStatus = 'Open' | 'PartiallyReceived' | 'Received' | 'Cancelled';

export interface PurchaseOrderLine {
  id: string;
  fuelProduct: FuelProduct;
  orderedLitres: number;
  unitCost: number;
  receivedLitres: number;
  remainingLitres: number;
  lineNet: number;
}

export interface PurchaseOrder {
  id: string;
  branchId: string;
  number: string;
  supplierId: string;
  supplierName: string;
  orderedAt: string;
  expectedOn: string | null;
  status: PurchaseOrderStatus;
  netTotal: number;
  vatTotal: number;
  total: number;
  notes: string | null;
  cancelReason: string | null;
  lines: PurchaseOrderLine[];
  deliveries: { id: string; deliveredAt: string; deliveryNoteNumber: string; tankNumber: number; receivedLitres: number }[];
  invoices: { id: string; invoiceNumber: string; total: number; status: SupplierInvoiceStatus }[];
  by: string;
}

export interface PurchaseOrderListItem {
  id: string;
  number: string;
  supplierId: string;
  supplierName: string;
  orderedAt: string;
  expectedOn: string | null;
  status: PurchaseOrderStatus;
  total: number;
  orderedLitres: number;
  receivedLitres: number;
  fuelCodes: string;
}

export type SupplierInvoiceStatus = 'Unpaid' | 'PartiallyPaid' | 'Paid' | 'Cancelled';

export interface SupplierPayment {
  id: string;
  paidAt: string;
  amount: number;
  method: string;
  reference: string | null;
  note: string | null;
  by: string;
  /** The whole payment; amount is the part that settled this bill. */
  paymentTotal: number;
  paidByBranchId: string;
}

export interface SupplierInvoice {
  id: string;
  branchId: string;
  supplierId: string;
  supplierName: string;
  purchaseOrderId: string | null;
  purchaseOrderNumber: string | null;
  invoiceNumber: string;
  invoiceDate: string;
  dueDate: string;
  netAmount: number;
  vatAmount: number;
  total: number;
  paidAmount: number;
  balance: number;
  status: SupplierInvoiceStatus;
  isOverdue: boolean;
  notes: string | null;
  cancelReason: string | null;
  payments: SupplierPayment[];
}

export interface Payables {
  outstanding: number;
  overdue: number;
  dueNext7Days: number;
  invoices: PagedResult<SupplierInvoice>;
}

export type ExpensePaidFrom = 'Safe' | 'Bank';

export interface Expense {
  id: string;
  branchId: string;
  categoryCode: string;
  expenseDate: string;
  description: string;
  vendor: string | null;
  netAmount: number;
  vatAmount: number;
  total: number;
  paidFrom: ExpensePaidFrom;
  reference: string | null;
  isVoided: boolean;
  voidReason: string | null;
  by: string;
  createdAt: string;
  bankAccountId: string | null;
}

export interface Expenses {
  from: string;
  to: string;
  total: number;
  vat: number;
  byCategory: { categoryCode: string; total: number }[];
  items: PagedResult<Expense>;
}

// ---------- Phase 10: bank book, supplier payments over several bills, branch transfers ----------

export interface BranchRef { id: string; code: string; name: string; nameAr: string | null }

export interface BankAccount {
  id: string; branchId: string; bankName: string; accountName: string; accountNumber: string | null; isActive: boolean; balance: number;
}

export type BankEntryKind =
  | 'OpeningBalance' | 'Deposit' | 'SupplierPayment' | 'Expense' | 'TransferOut' | 'TransferIn' | 'CardSettlement' | 'Withdrawal'
  | 'BankCharge' | 'OtherIn' | 'OtherOut' | 'Reversal';

export interface BankEntry {
  id: string; kind: BankEntryKind; amount: number; occurredAt: string; reference: string | null; note: string | null; by: string;
  supplierPaymentId: string | null; expenseId: string | null; branchTransferId: string | null;
}

export interface BankBook { account: BankAccount; inThisMonth: number; outThisMonth: number; entries: PagedResult<BankEntry> }

export interface PaymentAllocation { invoiceId: string; invoiceNumber: string; branchId: string; branchCode: string; amount: number }

export interface SupplierPaymentDetail {
  id: string; branchId: string; branchCode: string; supplierId: string; supplierName: string; paidAt: string; amount: number; method: string;
  bankAccount: string | null; reference: string | null; note: string | null; by: string; allocations: PaymentAllocation[];
  transferNumbers: string[];
}

export interface OpenBill {
  id: string; branchId: string; branchCode: string; branchName: string; branchNameAr: string | null; invoiceNumber: string;
  invoiceDate: string; dueDate: string; total: number; paidAmount: number; balance: number; isOverdue: boolean;
}

export interface SupplierBranchBalance {
  branchId: string; branchCode: string; branchName: string; branchNameAr: string | null; outstanding: number; overdue: number; openBills: number;
}

export interface SupplierStatement {
  supplier: Supplier; branches: SupplierBranchBalance[]; openBills: OpenBill[]; payments: SupplierPaymentDetail[];
}

export type BranchTransferKind = 'Money' | 'BillPayment';
export type BranchTransferStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled';

export interface BranchTransfer {
  id: string; number: string; kind: BranchTransferKind; status: BranchTransferStatus; from: BranchRef; to: BranchRef; amount: number;
  occurredAt: string; fromAccount: string | null; toAccount: string | null; supplierPaymentId: string | null; reference: string | null;
  note: string | null; by: string; createdAt: string; decidedBy: string | null; decidedAt: string | null; rejectReason: string | null;
  canDecide: boolean; canCancel: boolean;
}

export interface BranchDebt { debtor: BranchRef; creditor: BranchRef; amount: number }
export interface BranchPosition { branch: BranchRef; cash: number; bank: number; owedToBranch: number; owedByBranch: number; pendingTransfers: number }
export interface MoneyPosition { branches: BranchPosition[]; totalCash: number; totalBank: number; debts: BranchDebt[]; pendingApprovals: number }
export interface TransferDestination { branch: BranchRef; bankAccounts: { id: string; bankName: string; accountName: string }[] }

export interface TankOutlook {
  tankId: string; tankNumber: number; currentLevel: number; minLevel: number; averageDailyLitres: number; daysOfHistory: number;
  enoughHistory: boolean; daysToReorder: number | null; daysToEmpty: number | null; reorderBy: string | null;
}

export type FuelOrderAction = 'OrderToday' | 'OrderLater' | 'OnTheWay' | 'NoPace';
export interface FuelOrder {
  fuelProductId: string; fuelCode: string; fuelName: string; fuelNameAr: string | null; colorHex: string; level: number; capacity: number;
  minLevel: number; perDay: number; roughPace: boolean; daysLeft: number | null; onOrder: number; action: FuelOrderAction; litres: number;
  orderOn: string; coversDays: number | null;
}
export interface FuelOrderPlan {
  today: string; shiftTotals: boolean; stockAsOf: string | null; reorderDays: number; coverDays: number; fuels: FuelOrder[];
}
export interface TankStart { tankId: string; tankNumber: number; fuelName: string; fuelNameAr: string | null; startingDailyLitres: number | null }
export interface SaveBranchAutomation {
  branchId: string; emailEnabled: boolean; sendAt: string; recipients: string[]; language: 'ar' | 'en'; monthTarget: number | null;
  reorderDays: number; coverDays: number; maxLoadLitres: number; roundToLitres: number;
  tanks: { tankId: string; startingDailyLitres: number | null }[];
}
export interface BranchAutomation extends Omit<SaveBranchAutomation, 'tanks'> {
  tanks: TankStart[]; emailReady: boolean; lastReportDay: string | null; lastSentAt: string | null; lastError: string | null;
}

// ---------- Phase 7: audit log, alerts, reports, dashboard ----------

export interface AuditChange { old: string | null; new: string | null }
export interface AuditLogEntry {
  id: string; occurredAt: string; userId: string | null; userName: string; action: string; entityType: string; entityId: string;
  branchId: string | null; changes: Record<string, AuditChange>;
}

export type NotificationKind = 'LowTank' | 'CashVariance' | 'WetStockVariance' | 'OverdueBill' | 'CalibrationDue' | 'PumpFault' | 'ZatcaIssue';
export type NotificationSeverity = 'Info' | 'Warning' | 'Critical';
export interface AppNotification {
  id: string; branchId: string; kind: NotificationKind; severity: NotificationSeverity; params: Record<string, string>; link: string;
  raisedAt: string; resolvedAt: string | null; isRead: boolean;
}
export interface UnreadCount { count: number; critical: number }

export interface SalesTotalsReport { invoices: number; voided: number; litres: number; net: number; vat: number; total: number }
export interface DailySales { day: string; invoices: number; litres: number; net: number; vat: number; total: number }
export interface FuelSales { fuelProductId: string; fuelCode: string; fuelName: string; fuelNameAr: string | null; litres: number; net: number; total: number }
export interface SalesReport {
  from: string; to: string; totals: SalesTotalsReport; days: DailySales[]; byFuel: FuelSales[]; byPayment: { method: string; amount: number }[];
}
export interface FuelMargin {
  fuelProductId: string; fuelCode: string; fuelName: string; fuelNameAr: string | null; litres: number; revenue: number;
  unitCost: number | null; cost: number | null; margin: number | null; marginPerLitre: number | null;
}
export interface MarginReport {
  from: string; to: string; fuels: FuelMargin[]; revenue: number; fuelCost: number | null; grossMargin: number | null; expenses: number;
  operatingResult: number | null; costsComplete: boolean;
}
export interface DailyFuel { fuelProductId: string; opening: number; received: number; sold: number; adjusted: number; closing: number }
export interface DailyRow {
  day: string; shiftOpen: boolean; litres: number; sales: number; card: number; cash: number; cashVariance: number; expenses: number;
  supplierPayments: number; other: number; safeOpening: number; safeClosing: number; bankOpening: number; bankClosing: number; fuels: DailyFuel[];
}
export interface DailyReport {
  from: string; to: string; fuels: { id: string; code: string; name: string; nameAr: string | null; colorHex: string }[]; days: DailyRow[];
}
export interface VatReport {
  from: string; to: string; salesNet: number; outputVat: number; purchasesNet: number; purchasesVat: number; expensesNet: number;
  expensesVat: number; inputVat: number; netVatDue: number; simplifiedInvoices: number; standardInvoices: number;
}

export interface DaySalesPoint { day: string; total: number; litres: number }
export interface TankLevel {
  id: string; number: number; fuelCode: string; fuelName: string; fuelNameAr: string | null; colorHex: string; level: number; capacity: number; minLevel: number;
}
export interface BranchDashboard {
  today: string; todaySales: SalesTotalsReport; last14Days: DaySalesPoint[]; tanks: TankLevel[];
  openShift: { id: string; number: number; openedAt: string } | null; alerts: UnreadCount; safeBalance: number | null; owed: number | null;
  overdue: number | null; lastClosedDay: string | null; monthExpenses: number | null;
}
export interface BranchOverview {
  branchId: string; code: string; name: string; nameAr: string | null; todayTotal: number; todayLitres: number; shiftOpen: boolean;
  lowTanks: number; activeAlerts: number; owed: number; lastClosedDay: string | null;
}

// ---------- Phase 8: ZATCA monitor ----------

export type ZatcaCheckStatus = 'Pass' | 'Info' | 'Warning' | 'Fail';
export type ZatcaCheckCode =
  | 'sellerVat' | 'sellerArabicName' | 'sellerAddress' | 'sellerCr' | 'sequence' | 'chain' | 'unchained' | 'totals' | 'buyerVat' | 'voidReason'
  | 'nationalAddress' | 'onboarding' | 'notSigned' | 'pending' | 'rejected' | 'warnings';
export interface ZatcaIssue { invoiceId: string | null; invoiceNumber: string | null; detail: string | null }
export interface ZatcaCheck { code: ZatcaCheckCode; status: ZatcaCheckStatus; count: number; examples: ZatcaIssue[] }
export interface ZatcaCompliance {
  from: string; to: string; invoices: number; simplified: number; standard: number; voided: number; chained: number;
  seller: ZatcaCheck[]; invoiceChecks: ZatcaCheck[]; phase2Enabled: boolean; environment: string;
  phase2: ZatcaPhase2Summary | null;
}

// ---------- ZATCA phase 2 (Fatoora) ----------

export type ZatcaDeviceStatus = 'CsrCreated' | 'ComplianceIssued' | 'CompliancePassed' | 'Active' | 'Retired';
export type ZatcaDocumentStatus = 'Pending' | 'Reported' | 'Cleared' | 'AcceptedWithWarnings' | 'Rejected';
export type ZatcaDocumentType = 'Invoice' | 'CreditNote';
/** What blocks onboarding a branch. */
export type ZatcaMissing = 'sellerVat' | 'sellerCr' | 'sellerArabicName' | 'street' | 'city' | 'buildingNumber' | 'district' | 'postalCode';

export interface ZatcaPhase2Summary {
  deviceStatus: ZatcaDeviceStatus | 'None'; certificateExpiresAt: string | null;
  documents: number; reported: number; cleared: number; warnings: number; pending: number; rejected: number;
}
export interface ZatcaDevice {
  id: string; environment: string; status: ZatcaDeviceStatus; commonName: string; serialNumber: string; invoiceTypes: string;
  createdAt: string; activatedAt: string | null; certificateExpiresAt: string | null; lastIcv: number; lastError: string | null;
}
export interface ZatcaBranchUnit {
  branchId: string; branchCode: string; branchName: string; branchNameAr: string | null; device: ZatcaDevice | null; missing: ZatcaMissing[];
}
export interface ZatcaSetup {
  phase2Enabled: boolean; environment: string; environmentValid: boolean; keyConfigured: boolean; invoiceTypes: string; branches: ZatcaBranchUnit[];
}
export interface ZatcaMessage { type: 'ERROR' | 'WARNING' | string; code: string; message: string }
export interface ZatcaDocument {
  id: string; saleInvoiceId: string; number: string; type: ZatcaDocumentType; kind: InvoiceKind; icv: number; uuid: string;
  status: ZatcaDocumentStatus; attempts: number; createdAt: string; lastAttemptAt: string | null; nextAttemptAt: string | null;
  completedAt: string | null; lastHttpStatus: number | null; messages: ZatcaMessage[];
}
