export interface UnitAccess {
  organizationId: number;
  organizationName: string;
  orgUnitId: number;
  unitName: string;
  unitCode: string;
  unitType: string;
  path: string;
  roleName: string;
}

export interface AuthSession {
  userId: number;
  email: string;
  fullName: string;
  employeeCode: string;
  organizationId: number | null;
  organizationName: string | null;
  activeOrgUnitId: number | null;
  activeUnitName: string | null;
  activeUnitPath: string | null;
  activeRole: string | null;
  roles: string[];
  permissions: string[];
  isPlatformAdmin: boolean;
  unitAccess: UnitAccess[];
  expiresAtUtc: string;
}

export interface SystemModuleFlag {
  name: string;
  enabled: boolean;
}

export interface SystemInfo {
  application: string;
  version: string;
  architecture: string;
  runtime: string;
  modules: SystemModuleFlag[];
}
