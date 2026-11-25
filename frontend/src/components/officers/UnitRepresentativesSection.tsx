import React, { useEffect, useState } from 'react';
import { Users, UserPlus, RefreshCw, ShieldOff, History, AlertCircle, CheckCircle2 } from 'lucide-react';
import {
  fetchUnitRepresentativesOverview,
  fetchUnitRepresentativesHistory,
  assignUnitRepresentative,
  replaceUnitRepresentative,
  revokeUnitRepresentative
} from '../../services/api';
import type {
  UnitRepresentativeOverviewDto,
  UnitRepresentativeAssignmentDto
} from '../../types/api';

interface UnitRepresentativesSectionProps {
  isRtl: boolean;
}

export const UnitRepresentativesSection: React.FC<UnitRepresentativesSectionProps> = ({ isRtl }) => {
  const [overview, setOverview] = useState<UnitRepresentativeOverviewDto | null>(null);
  const [history, setHistory] = useState<UnitRepresentativeAssignmentDto[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const [selectedUnitId, setSelectedUnitId] = useState<string>('');
  const [selectedUserId, setSelectedUserId] = useState<string>('');
  const [submitting, setSubmitting] = useState<boolean>(false);
  const [showHistory, setShowHistory] = useState<boolean>(false);

  const loadData = async () => {
    setLoading(true);
    setError(null);
    try {
      const [ov, hist] = await Promise.all([
        fetchUnitRepresentativesOverview(),
        fetchUnitRepresentativesHistory()
      ]);
      setOverview(ov);
      setHistory(hist);
      if (!selectedUnitId && ov.operationalUnits.length > 0) {
        setSelectedUnitId(ov.operationalUnits[0].unitId);
      }
      if (!selectedUserId && ov.candidates.length > 0) {
        setSelectedUserId(ov.candidates[0].id);
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : (isRtl ? 'تعذر تحميل تكليفات ممثلي الجهات' : 'Failed to load representative assignments'));
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData();
  }, []);

  const selectedUnit = overview?.operationalUnits.find((u) => u.unitId === selectedUnitId);

  const handleAssignOrReplace = async (mode: 'assign' | 'replace') => {
    if (!selectedUnitId || !selectedUserId) return;
    setSubmitting(true);
    setError(null);
    setNotice(null);
    try {
      if (mode === 'replace') {
        await replaceUnitRepresentative({ userId: selectedUserId, organizationalUnitId: selectedUnitId });
        setNotice(isRtl ? 'تم استبدال ممثل الجهة وحفظ السجل التاريخي بنجاح.' : 'Representative replaced and historical record preserved.');
      } else {
        await assignUnitRepresentative({ userId: selectedUserId, organizationalUnitId: selectedUnitId });
        setNotice(isRtl ? 'تم تكليف ممثل الجهة بنجاح.' : 'Representative assigned successfully.');
      }
      await loadData();
    } catch (err) {
      setError(err instanceof Error ? err.message : (isRtl ? 'تعذر تنفيذ العملية' : 'Operation failed'));
    } finally {
      setSubmitting(false);
    }
  };

  const handleRevoke = async (assignmentId: string) => {
    setSubmitting(true);
    setError(null);
    setNotice(null);
    try {
      await revokeUnitRepresentative(assignmentId);
      setNotice(isRtl ? 'تم إنهاء التكليف وسحب الصلاحية فوراً مع حفظ السجل التاريخي.' : 'Assignment revoked immediately with history preserved.');
      await loadData();
    } catch (err) {
      setError(err instanceof Error ? err.message : (isRtl ? 'تعذر إنهاء التكليف' : 'Failed to revoke assignment'));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="bg-white rounded-xl border border-zu-border p-6 shadow-xs space-y-5" data-testid="unit-representatives-section">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h3 className="text-base font-bold text-zu-text flex items-center gap-2">
            <Users className="w-4 h-4 text-zu-primary" />
            <span>{isRtl ? 'إدارة ممثلي الكليات والجهات المؤسسية (23 جهة)' : 'University-Wide College & Entity Representative Lifecycle (23 Entities)'}</span>
          </h3>
          <p className="text-xs text-zu-text-muted mt-0.5">
            {isRtl
              ? 'تكليف واستبدال وإنهاء ممثلي الكليات الـ 16 والوحدات الإدارية والخدمية مع عزل صارم لكل جهة وحفظ السجل التاريخي'
              : 'Appoint, replace, and revoke strictly entity-scoped representatives across all 16 colleges and 7 service/admin units'}
          </p>
        </div>

        <div className="flex items-center gap-2">
          <button
            type="button"
            data-testid="unit-rep-toggle-history-btn"
            onClick={() => setShowHistory((v) => !v)}
            className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg border border-zu-border text-xs font-semibold hover:bg-slate-50"
          >
            <History className="w-3.5 h-3.5" />
            <span>{isRtl ? `السجل التاريخي (${history.length})` : `History (${history.length})`}</span>
          </button>
          <button
            type="button"
            onClick={loadData}
            disabled={loading}
            className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg border border-zu-border text-xs font-semibold hover:bg-slate-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            <span>{isRtl ? 'تحديث' : 'Refresh'}</span>
          </button>
        </div>
      </div>

      {error && (
        <div className="p-3 rounded-lg bg-red-50 border border-red-200 text-xs text-red-800 flex items-center gap-2">
          <AlertCircle className="w-4 h-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}
      {notice && (
        <div className="p-3 rounded-lg bg-emerald-50 border border-emerald-200 text-xs text-emerald-800 flex items-center gap-2">
          <CheckCircle2 className="w-4 h-4 shrink-0" />
          <span>{notice}</span>
        </div>
      )}

      {/* Assignment Form */}
      <div className="grid grid-cols-1 md:grid-cols-3 gap-3 p-4 rounded-xl bg-slate-50 border border-zu-border text-xs">
        <div>
          <label className="block font-bold text-zu-text mb-1">
            {isRtl ? 'الجهة / الكلية المستهدفة' : 'Target College / Entity'}
          </label>
          <select
            data-testid="unit-rep-select-unit"
            value={selectedUnitId}
            onChange={(e) => setSelectedUnitId(e.target.value)}
            className="w-full p-2 rounded-lg border border-zu-border bg-white"
          >
            {(overview?.operationalUnits ?? []).map((u) => (
              <option key={u.unitId} value={u.unitId}>
                {isRtl ? u.nameAr : u.nameEn} ({u.code})
              </option>
            ))}
          </select>
        </div>

        <div>
          <label className="block font-bold text-zu-text mb-1">
            {isRtl ? 'المستخدم المرشح' : 'Candidate User'}
          </label>
          <select
            data-testid="unit-rep-select-user"
            value={selectedUserId}
            onChange={(e) => setSelectedUserId(e.target.value)}
            className="w-full p-2 rounded-lg border border-zu-border bg-white"
          >
            {(overview?.candidates ?? []).map((c) => (
              <option key={c.id} value={c.id}>
                {c.employeeNumber ? `[${c.employeeNumber}] ` : ''}{isRtl ? c.fullNameAr : c.fullNameEn} ({c.username})
              </option>
            ))}
          </select>
        </div>

        <div className="flex items-end gap-2">
          <button
            type="button"
            data-testid="unit-rep-assign-btn"
            disabled={submitting || !selectedUnitId || !selectedUserId}
            onClick={() => handleAssignOrReplace('assign')}
            className="flex-1 inline-flex items-center justify-center gap-1.5 px-3 py-2 rounded-lg bg-zu-primary hover:bg-zu-primary-dark text-white font-bold disabled:opacity-50"
          >
            <UserPlus className="w-3.5 h-3.5" />
            <span>{isRtl ? 'تكليف' : 'Assign'}</span>
          </button>
          {selectedUnit?.activeAssignmentId && (
            <button
              type="button"
              data-testid="unit-rep-replace-btn"
              disabled={submitting || !selectedUnitId || !selectedUserId}
              onClick={() => handleAssignOrReplace('replace')}
              className="flex-1 inline-flex items-center justify-center gap-1.5 px-3 py-2 rounded-lg bg-amber-600 hover:bg-amber-700 text-white font-bold disabled:opacity-50"
            >
              <span>{isRtl ? 'استبدال الفعّال' : 'Replace Active'}</span>
            </button>
          )}
        </div>
      </div>

      {/* Per-Unit Current Assignment Table */}
      <div className="overflow-x-auto">
        <table className="w-full text-xs border-collapse">
          <thead>
            <tr className="border-b border-zu-border text-zu-text-muted text-start">
              <th className="py-2 px-2 text-start">{isRtl ? 'الرمز' : 'Code'}</th>
              <th className="py-2 px-2 text-start">{isRtl ? 'الكلية / الجهة' : 'Entity'}</th>
              <th className="py-2 px-2 text-start">{isRtl ? 'الممثل الفعّال' : 'Active Representative'}</th>
              <th className="py-2 px-2 text-start">{isRtl ? 'إجراء' : 'Action'}</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-zu-border/60">
            {(overview?.operationalUnits ?? []).map((u) => (
              <tr key={u.unitId} data-testid={`unit-rep-row-${u.code}`}>
                <td className="py-2 px-2 font-mono">{u.code}</td>
                <td className="py-2 px-2 font-semibold">{isRtl ? u.nameAr : u.nameEn}</td>
                <td className="py-2 px-2">
                  {u.activeUserNameAr ? (
                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full bg-emerald-50 text-emerald-800 font-semibold">
                      {u.activeUserEmployeeNumber ? `${u.activeUserEmployeeNumber} — ` : ''}{u.activeUserNameAr}
                    </span>
                  ) : (
                    <span className="text-zu-text-muted">{isRtl ? 'غير مكلّف' : 'Unassigned'}</span>
                  )}
                </td>
                <td className="py-2 px-2">
                  {u.activeAssignmentId && (
                    <button
                      type="button"
                      data-testid={`unit-rep-revoke-${u.code}`}
                      disabled={submitting}
                      onClick={() => handleRevoke(u.activeAssignmentId!)}
                      className="inline-flex items-center gap-1 px-2.5 py-1 rounded bg-rose-50 hover:bg-rose-100 text-rose-700 font-bold"
                    >
                      <ShieldOff className="w-3 h-3" />
                      <span>{isRtl ? 'إنهاء' : 'Revoke'}</span>
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {/* Historical Records */}
      {showHistory && (
        <div className="pt-3 border-t border-zu-border space-y-2" data-testid="unit-rep-history-list">
          <h4 className="text-xs font-bold text-zu-text">{isRtl ? 'سجل التكليفات التاريخي' : 'Representative Assignment History'}</h4>
          <div className="max-h-56 overflow-y-auto space-y-1.5">
            {history.map((h) => (
              <div key={h.id} className="p-2 rounded-lg border border-zu-border bg-slate-50 flex items-center justify-between text-[11px]">
                <div>
                  <span className="font-mono me-2">{h.unitCode}</span>
                  <span className="font-bold">{isRtl ? h.fullNameAr : h.fullNameEn}</span>
                  <span className="text-zu-text-muted ms-2">({h.roleName})</span>
                </div>
                <span className={`px-2 py-0.5 rounded font-bold ${h.isActive ? 'bg-emerald-100 text-emerald-800' : 'bg-slate-200 text-slate-700'}`}>
                  {h.isActive ? (isRtl ? 'فعّال' : 'Active') : (isRtl ? 'منتهٍ' : 'Revoked')}
                </span>
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
};
