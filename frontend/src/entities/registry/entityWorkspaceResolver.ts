import type { OrganizationalUnit } from '../../types/api';
import {
  ENTITY_WORKSPACE_REGISTRY,
  STRUCTURAL_UNIT_CODES
} from './entityWorkspaceRegistry';
import type { EntityWorkspaceDefinition, WorkspaceResolutionResult } from './entityWorkspaceTypes';

export function isSupportedOperationalUnitCode(code: string | null | undefined): boolean {
  if (!code) return false;
  return Object.prototype.hasOwnProperty.call(ENTITY_WORKSPACE_REGISTRY, code.trim().toUpperCase());
}

export function getWorkspaceDefinitionByCode(
  code: string | null | undefined
): EntityWorkspaceDefinition | null {
  if (!code) return null;
  const normalized = code.trim().toUpperCase();
  return ENTITY_WORKSPACE_REGISTRY[normalized] ?? null;
}

export function resolveEntityWorkspace(
  unitOrCode: OrganizationalUnit | string | null | undefined,
  units: OrganizationalUnit[] = []
): WorkspaceResolutionResult {
  if (!unitOrCode) {
    return { status: 'unmapped', unitCode: 'UNSPECIFIED', reason: 'UNKNOWN_UNIT_CODE' };
  }

  const unit =
    typeof unitOrCode === 'string'
      ? units.find(
          (u) =>
            u.code.toUpperCase() === unitOrCode.trim().toUpperCase() ||
            u.id === unitOrCode.trim()
        )
      : unitOrCode;

  const code = (typeof unitOrCode === 'string' ? unitOrCode : unit?.code ?? '').trim().toUpperCase();

  if (STRUCTURAL_UNIT_CODES.has(code)) {
    return {
      status: 'unmapped',
      unitCode: code,
      unit,
      reason: 'STRUCTURAL_ONLY_UNIT'
    };
  }

  const definition = getWorkspaceDefinitionByCode(code);
  if (!definition) {
    return {
      status: 'unmapped',
      unitCode: code || 'UNKNOWN',
      unit,
      reason: 'UNKNOWN_UNIT_CODE'
    };
  }

  if (!unit) {
    return {
      status: 'unmapped',
      unitCode: code,
      reason: 'MISSING_UNIT_RECORD'
    };
  }

  return {
    status: 'resolved',
    definition,
    unit
  };
}
