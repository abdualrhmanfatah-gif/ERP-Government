// Organization Shared Client — generated NSwag clients on the canonical
// apiFetchFn transport.

import {
  CostCentersClient,
  CreateCostCenterCommand as GeneratedCreateCostCenterCommand,
  CreateEmployeeCommand as GeneratedCreateEmployeeCommand,
  CreateOrganizationalUnitCommand,
  CreateProjectCommand as GeneratedCreateProjectCommand,
  EmployeesClient,
  OrganizationalUnitsClient,
  ProjectsClient,
  UpdateCostCenterRequest,
  UpdateEmployeeRequest,
  UpdateOrganizationalUnitRequest,
  UpdateProjectRequest,
} from '../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';
import type {
  OrganizationalUnitDto,
  EmployeeDto,
  CostCenterDto,
  ProjectDto,
  CreateOrgUnitCommand,
  UpdateOrgUnitCommand,
  CreateEmployeeCommand,
  UpdateEmployeeCommand,
  CreateCostCenterCommand,
  UpdateCostCenterCommand,
  CreateProjectCommand,
  UpdateProjectCommand,
} from './types';

const orgUnits = new OrganizationalUnitsClient(undefined, apiFetchFn);
const employees = new EmployeesClient(undefined, apiFetchFn);
const costCenters = new CostCentersClient(undefined, apiFetchFn);
const projects = new ProjectsClient(undefined, apiFetchFn);

// Generated processors treat date fields as Date objects: requests are formatted
// with local date components and responses are parsed into Date. The feature
// contract is "yyyy-MM-dd" strings, so convert at this boundary.
function parseDateOnly(value: string | undefined | null): Date | undefined {
  if (!value) return undefined;
  const [year, month, day] = value.slice(0, 10).split('-').map(Number);
  return new Date(year, month - 1, day);
}

function dateOnly(value: unknown): string | null | undefined {
  if (value === undefined || value === null) return value as undefined;
  if (value instanceof Date) return value.toISOString().slice(0, 10);
  return String(value).slice(0, 10);
}

function asEmployee(dto: unknown): EmployeeDto {
  const data = dto as Record<string, unknown>;
  return { ...data, hireDate: dateOnly(data.hireDate) } as unknown as EmployeeDto;
}

function asProject(dto: unknown): ProjectDto {
  const data = dto as Record<string, unknown>;
  return {
    ...data,
    startDate: dateOnly(data.startDate),
    endDate: dateOnly(data.endDate),
  } as unknown as ProjectDto;
}

// ─── Organizational Units ────────────────────────────────────────────────────

export const orgUnitsClient = {
  async list(): Promise<OrganizationalUnitDto[]> {
    return (await orgUnits.organizationalUnitsAll()) as unknown as OrganizationalUnitDto[];
  },

  async getById(id: number): Promise<OrganizationalUnitDto> {
    return (await orgUnits.organizationalUnitsGET(id)) as unknown as OrganizationalUnitDto;
  },

  async create(data: CreateOrgUnitCommand): Promise<void> {
    await orgUnits.organizationalUnitsPOST(new CreateOrganizationalUnitCommand({
      code: data.code,
      name: data.name,
      parentId: data.parentId,
    }));
  },

  async update(data: UpdateOrgUnitCommand): Promise<void> {
    await orgUnits.organizationalUnitsPUT(data.id, new UpdateOrganizationalUnitRequest({
      code: data.code,
      name: data.name,
      parentId: data.parentId,
      isActive: data.isActive,
    }));
  },

  async delete(id: number): Promise<void> {
    await orgUnits.organizationalUnitsDELETE(id);
  },
};

// ─── Employees ───────────────────────────────────────────────────────────────

export const employeesClient = {
  async list(): Promise<EmployeeDto[]> {
    return (await employees.employeesAll()).map(asEmployee);
  },

  async getById(id: number): Promise<EmployeeDto> {
    return asEmployee(await employees.employeesGET(id));
  },

  async create(data: CreateEmployeeCommand): Promise<void> {
    await employees.employeesPOST(new GeneratedCreateEmployeeCommand({
      employeeNumber: data.employeeNumber,
      name: data.name,
      organizationalUnitId: data.organizationalUnitId,
      jobTitle: data.jobTitle,
      jobGrade: data.jobGrade,
      hireDate: parseDateOnly(data.hireDate),
    }));
  },

  async update(data: UpdateEmployeeCommand): Promise<void> {
    await employees.employeesPUT(data.id, new UpdateEmployeeRequest({
      employeeNumber: data.employeeNumber,
      name: data.name,
      organizationalUnitId: data.organizationalUnitId,
      jobTitle: data.jobTitle,
      jobGrade: data.jobGrade,
      hireDate: parseDateOnly(data.hireDate),
      employmentStatus: data.employmentStatus,
      isActive: data.isActive,
    }));
  },

  async delete(id: number): Promise<void> {
    await employees.employeesDELETE(id);
  },
};

// ─── Cost Centers ────────────────────────────────────────────────────────────

export const costCentersClient = {
  async list(): Promise<CostCenterDto[]> {
    return (await costCenters.costCentersAll()) as unknown as CostCenterDto[];
  },

  async getById(id: number): Promise<CostCenterDto> {
    return (await costCenters.costCentersGET(id)) as unknown as CostCenterDto;
  },

  async create(data: CreateCostCenterCommand): Promise<void> {
    await costCenters.costCentersPOST(new GeneratedCreateCostCenterCommand({
      code: data.code,
      name: data.name,
      organizationUnitId: data.organizationUnitId,
      budgetLimit: data.budgetLimit,
    }));
  },

  async update(data: UpdateCostCenterCommand): Promise<void> {
    await costCenters.costCentersPUT(data.id, new UpdateCostCenterRequest({
      code: data.code,
      name: data.name,
      organizationUnitId: data.organizationUnitId,
      budgetLimit: data.budgetLimit,
      isActive: data.isActive,
    }));
  },

  async delete(id: number): Promise<void> {
    await costCenters.costCentersDELETE(id);
  },
};

// ─── Projects ────────────────────────────────────────────────────────────────

export const projectsClient = {
  async list(): Promise<ProjectDto[]> {
    return (await projects.projectsAll()).map(asProject);
  },

  async getById(id: number): Promise<ProjectDto> {
    return asProject(await projects.projectsGET(id));
  },

  async create(data: CreateProjectCommand): Promise<void> {
    await projects.projectsPOST(new GeneratedCreateProjectCommand({
      code: data.code,
      name: data.name,
      fundId: data.fundId,
      costCenterId: data.costCenterId,
      startDate: parseDateOnly(data.startDate),
      endDate: parseDateOnly(data.endDate),
      budgetAmount: data.budgetAmount,
    }));
  },

  async update(data: UpdateProjectCommand): Promise<void> {
    await projects.projectsPUT(data.id, new UpdateProjectRequest({
      code: data.code,
      name: data.name,
      fundId: data.fundId,
      costCenterId: data.costCenterId,
      startDate: parseDateOnly(data.startDate),
      endDate: parseDateOnly(data.endDate),
      budgetAmount: data.budgetAmount,
      status: data.status,
      isActive: data.isActive,
    }));
  },

  async delete(id: number): Promise<void> {
    await projects.projectsDELETE(id);
  },
};
