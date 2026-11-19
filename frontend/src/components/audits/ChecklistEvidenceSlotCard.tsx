import React, { useEffect, useState } from 'react';
import { Link2, Trash2, Save, AlertTriangle, FileCheck } from 'lucide-react';
import type {
  AuditChecklistRequiredEvidenceSlotDto,
  ChecklistEvidenceSlotCondition,
  EvidenceVersionDto,
  LinkChecklistEvidenceRequest,
  UpdateChecklistEvidenceObservationRequest
} from '../../types/api';

interface ChecklistEvidenceSlotCardProps {
  slot: AuditChecklistRequiredEvidenceSlotDto;
  auditVersions: EvidenceVersionDto[];
  canMutate: boolean;
  isRtl: boolean;
  onSaveObservation: (itemId: string, req: UpdateChecklistEvidenceObservationRequest) => Promise<void>;
  onLinkEvidence: (itemId: string, req: LinkChecklistEvidenceRequest) => Promise<void>;
  onUnlinkEvidence: (linkId: string) => Promise<void>;
}

const SLOT_CONDITIONS: { value: ChecklistEvidenceSlotCondition; ar: string; en: string }[] = [
  { value: 'NotSubmitted', ar: 'لم يُقدّم بعد (NotSubmitted)', en: 'Not Submitted' },
  { value: 'Submitted', ar: 'مُقدّم (Submitted)', en: 'Submitted' },
  { value: 'Missing', ar: 'مفقود (Missing)', en: 'Missing' },
  { value: 'Outdated', ar: 'منتهي الصلاحية / قديم (Outdated)', en: 'Outdated' },
  { value: 'DraftUnsigned', ar: 'مسودة غير موقّعة (DraftUnsigned)', en: 'Draft / Unsigned' },
  { value: 'Verified', ar: 'مُتحقق ومعتمد (Verified)', en: 'Verified' }
];

export const ChecklistEvidenceSlotCard: React.FC<ChecklistEvidenceSlotCardProps> = ({
  slot,
  auditVersions,
  canMutate,
  isRtl,
  onSaveObservation,
  onLinkEvidence,
  onUnlinkEvidence
}) => {
  const [condition, setCondition] = useState<string>(slot.slotCondition || 'NotSubmitted');
  const [note, setNote] = useState<string>(slot.observationNote || '');
  const [selectedVersionId, setSelectedVersionId] = useState<string>(auditVersions[0]?.id || '');
  const [busy, setBusy] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    setCondition(slot.slotCondition || 'NotSubmitted');
    setNote(slot.observationNote || '');
  }, [slot.requiredEvidenceItemId, slot.slotCondition, slot.observationNote]);

  useEffect(() => {
    if (!selectedVersionId && auditVersions.length > 0) {
      setSelectedVersionId(auditVersions[0].id);
    }
  }, [auditVersions, selectedVersionId]);

  const handleSaveSlot = async () => {
    setBusy(true);
    setError(null);
    try {
      await onSaveObservation(slot.requiredEvidenceItemId, {
        slotCondition: condition,
        observationNote: note.trim() || null
      });
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر تحديث حالة الدليل.' : 'Failed to update evidence slot.'));
    } finally {
      setBusy(false);
    }
  };

  const handleLink = async () => {
    if (!selectedVersionId) return;
    setBusy(true);
    setError(null);
    try {
      await onLinkEvidence(slot.requiredEvidenceItemId, {
        evidenceVersionId: selectedVersionId,
        observationNote: note.trim() || null
      });
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر ربط نسخة الدليل.' : 'Failed to link evidence version.'));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div
      data-testid={`evidence-slot-${slot.evidenceCode}`}
      className="p-3 rounded-lg border border-blue-200 bg-blue-50/30 space-y-2 text-xs"
    >
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <div className="flex flex-wrap items-center gap-1.5">
            <span dir="ltr" className="px-1.5 py-0.5 rounded bg-blue-900 text-white font-mono text-[10px]">
              {slot.evidenceCode}
            </span>
            <span className="font-bold text-blue-950">{slot.evidenceNameAr}</span>
          </div>
          {slot.evidenceNameEn && (
            <p dir="ltr" className="text-[11px] text-zu-text-muted mt-0.5">
              {slot.evidenceNameEn}
            </p>
          )}
        </div>
        <span className="px-2 py-0.5 rounded bg-white border border-blue-200 text-[10px] font-bold text-blue-800">
          {slot.slotCondition}
        </span>
      </div>

      {canMutate && (
        <div className="grid grid-cols-1 md:grid-cols-3 gap-2 text-[11px]">
          <select
            value={condition}
            onChange={e => setCondition(e.target.value)}
            disabled={busy}
            className="p-1.5 border border-zu-border rounded bg-white"
          >
            {SLOT_CONDITIONS.map(opt => (
              <option key={opt.value} value={opt.value}>
                {isRtl ? opt.ar : opt.en}
              </option>
            ))}
          </select>
          <input
            value={note}
            onChange={e => setNote(e.target.value)}
            disabled={busy}
            placeholder={isRtl ? 'ملاحظة على حالة الدليل (ناقص / مسودة / منتهي الصلاحية)...' : 'Observation note...'}
            className="p-1.5 border border-zu-border rounded bg-white"
          />
          <button
            type="button"
            onClick={handleSaveSlot}
            disabled={busy}
            className="px-2.5 py-1.5 rounded bg-blue-700 hover:bg-blue-800 text-white font-bold flex items-center justify-center gap-1 disabled:opacity-50"
          >
            <Save className="w-3.5 h-3.5" />
            <span>{isRtl ? 'حفظ حالة الدليل' : 'Save Slot'}</span>
          </button>
        </div>
      )}

      {canMutate && auditVersions.length > 0 && (
        <div className="flex flex-wrap items-center gap-2 text-[11px]">
          <select
            value={selectedVersionId}
            onChange={e => setSelectedVersionId(e.target.value)}
            disabled={busy}
            className="flex-1 min-w-[200px] p-1.5 border border-zu-border rounded bg-white"
          >
            {auditVersions.map(v => (
              <option key={v.id} value={v.id}>
                [{v.documentCode} v{v.versionNumber}] {v.originalFileName} ({v.fileSecurityScanStatus} / {v.lifecycleStatus})
              </option>
            ))}
          </select>
          <button
            type="button"
            onClick={handleLink}
            disabled={busy || !selectedVersionId}
            className="px-2.5 py-1.5 rounded border border-blue-600 text-blue-700 bg-white hover:bg-blue-50 font-bold flex items-center gap-1 disabled:opacity-50"
          >
            <Link2 className="w-3.5 h-3.5" />
            <span>{isRtl ? 'ربط الدليل بهذا البند' : 'Link Evidence'}</span>
          </button>
        </div>
      )}

      {slot.linkedEvidence.length > 0 && (
        <div className="space-y-1">
          {slot.linkedEvidence.map(link => (
            <div
              key={link.linkId}
              className="p-2 rounded bg-white border border-blue-200 flex flex-wrap items-center justify-between gap-2 text-[11px]"
            >
              <div className="flex items-center gap-1.5">
                <FileCheck className="w-3.5 h-3.5 text-emerald-600 shrink-0" />
                <span className="font-mono font-bold" dir="ltr">
                  {link.documentCode} v{link.versionNumber}
                </span>
                <span>{link.fileName}</span>
                <span className="px-1.5 py-0.5 rounded bg-slate-100 text-[10px] font-mono">
                  {link.fileSecurityScanStatus} · {link.technicalValidationStatus}
                </span>
              </div>
              {canMutate && (
                <button
                  type="button"
                  onClick={() => onUnlinkEvidence(link.linkId)}
                  disabled={busy}
                  className="p-1 text-rose-600 hover:bg-rose-50 rounded"
                  title={isRtl ? 'فك الربط' : 'Unlink'}
                >
                  <Trash2 className="w-3.5 h-3.5" />
                </button>
              )}
            </div>
          ))}
        </div>
      )}

      {error && (
        <div className="p-2 rounded bg-rose-50 border border-rose-200 text-rose-800 text-[11px] flex items-center gap-1.5">
          <AlertTriangle className="w-3.5 h-3.5 shrink-0" />
          <span>{error}</span>
        </div>
      )}
    </div>
  );
};

