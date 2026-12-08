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
}

export interface SaveBranch {
  code: string;
  name: string;
  nameAr: string | null;
  address: string | null;
  city: string | null;
  phone: string | null;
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
