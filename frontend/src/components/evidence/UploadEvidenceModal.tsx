import React, { useState, useEffect } from 'react';
import { X, Upload, AlertCircle, RefreshCw, CheckCircle2 } from 'lucide-react';
import { uploadEvidenceVersion } from '../../services/api';
import type { EvidenceDocumentDto, EvidenceVersionDto, IsoRequirementCatalogDto } from '../../types/api';

interface UploadEvidenceModalProps {
  isOpen: boolean;
  onClose: () => void;
  onSuccess: (version: EvidenceVersionDto) => void;
  auditId: string;
  documents: EvidenceDocumentDto[];
  initialDocumentId?: string;
  requirements?: IsoRequirementCatalogDto[];
  isRtl: boolean;
}

const ALLOWED_EXTENSIONS = ['.pdf', '.docx', '.xlsx', '.png', '.jpg', '.jpeg'];
const MAX_FILE_SIZE_BYTES = 15 * 1024 * 1024; // 15 MB

export const UploadEvidenceModal: React.FC<UploadEvidenceModalProps> = ({
  isOpen,
  onClose,
  onSuccess,
  auditId,
  documents,
  initialDocumentId,
  requirements = [],
  isRtl,
}) => {
  const [selectedDocId, setSelectedDocId] = useState<string>(
    initialDocumentId || (documents.length > 0 ? documents[0].id : '')
  );
  const [selectedRequirementId, setSelectedRequirementId] = useState<string>('');
  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [revisionReason, setRevisionReason] = useState<string>('');
  const [submitting, setSubmitting] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);
  const [fileValidationMessage, setFileValidationMessage] = useState<string | null>(null);

  useEffect(() => {
    if (isOpen) {
      if (initialDocumentId) {
        setSelectedDocId(initialDocumentId);
      } else if (documents.length > 0) {
        setSelectedDocId(documents[0].id);
      }
    }
  }, [isOpen, documents, initialDocumentId]);

  if (!isOpen) return null;

  const handleFileChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    setError(null);
    setFileValidationMessage(null);
    const files = e.target.files;
    if (!files || files.length === 0) {
      setSelectedFile(null);
      return;
    }

    const file = files[0];
    const fileName = file.name.toLowerCase();

    // Check double extension
    const parts = fileName.split('.');
    if (parts.length > 2) {
      const msg = isRtl
        ? `تنبيه أمني: الملف (${file.name}) يحتوي على امتداد مزدوج غير مسموح به.`
        : `Security warning: File (${file.name}) contains a forbidden double extension.`;
      setFileValidationMessage(msg);
      setSelectedFile(null);
      return;
    }

    // Check extension whitelist
    const ext = '.' + parts[parts.length - 1];
    if (!ALLOWED_EXTENSIONS.includes(ext)) {
      const msg = isRtl
        ? `نوع الملف (${ext}) غير مدعوم. الامتدادات المسموح بها هي: PDF, DOCX, XLSX, PNG, JPG, JPEG.`
        : `Unsupported file type (${ext}). Allowed formats: PDF, DOCX, XLSX, PNG, JPG, JPEG.`;
      setFileValidationMessage(msg);
      setSelectedFile(null);
      return;
    }

    // Check max file size
    if (file.size > MAX_FILE_SIZE_BYTES) {
      const msg = isRtl
        ? `حجم الملف (${(file.size / (1024 * 1024)).toFixed(2)} ميجابايت) يتجاوز الحد الأقصى المسموح به (15 ميجابايت).`
        : `File size exceeds the 15 MB limit.`;
      setFileValidationMessage(msg);
      setSelectedFile(null);
      return;
    }

    setSelectedFile(file);
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();

    if (!selectedDocId) {
      setError(isRtl ? 'يرجى اختيار وثيقة الدليل المرتبطة.' : 'Please select an evidence document.');
      return;
    }

    if (!selectedFile) {
      setError(isRtl ? 'يرجى إرفاق ملف الدليل.' : 'Please attach an evidence file.');
      return;
    }

    const cleanReason = revisionReason.trim();
    if (!cleanReason || cleanReason.length < 3) {
      setError(
        isRtl
          ? 'مبرر رفع النسخة إلزامي ويجب ألا يقل عن 3 أحرف طبقاً للضوابط المؤسسية.'
          : 'Revision reason is required and must be at least 3 characters long.'
      );
      return;
    }

    setSubmitting(true);
    setError(null);

    try {
      const formData = new FormData();
      formData.append('file', selectedFile);
      formData.append('AuditId', auditId);
      formData.append('EvidenceDocumentId', selectedDocId);
      if (selectedRequirementId) {
        formData.append('IsoRequirementId', selectedRequirementId);
      }
      formData.append('RevisionReason', cleanReason);

      const uploadedVersion = await uploadEvidenceVersion(formData);
      setSelectedFile(null);
      setRevisionReason('');
      setSelectedRequirementId('');
      onSuccess(uploadedVersion);
      onClose();
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : (isRtl ? 'فشل رفع نسخة الدليل' : 'Failed to upload version');
      setError(msg);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/40 backdrop-blur-xs flex items-center justify-center p-4">
      <div className="bg-white rounded-xl shadow-2xl border border-zu-border w-full max-w-lg overflow-hidden animate-in fade-in zoom-in-95 duration-150">
        {/* Header */}
        <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex items-center justify-between">
          <div className="flex items-center gap-2">
            <div className="p-2 bg-amber-100 rounded-lg text-amber-700">
              <Upload className="w-5 h-5" />
            </div>
            <div>
              <h3 className="text-sm font-bold text-zu-text">
                {isRtl ? 'رفع نسخة دليل تدقيقي جديدة' : 'Upload New Evidence Version'}
              </h3>
              <p className="text-xs text-zu-text-muted">
                {isRtl ? 'إرفاق ملف رقمي مصادق عليه وفحصه هيكلياً' : 'Upload and validate new evidence file version'}
              </p>
            </div>
          </div>

          <button
            onClick={onClose}
            className="text-zu-text-muted hover:text-zu-text p-1.5 rounded-lg hover:bg-slate-100 transition-colors"
            title={isRtl ? 'إغلاق' : 'Close'}
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        {/* Form Body */}
        <form onSubmit={handleSubmit} className="p-5 space-y-4 text-xs">
          {error && (
            <div className="p-3 rounded-lg bg-red-50 border border-red-200 text-red-800 flex items-start gap-2">
              <AlertCircle className="w-4 h-4 text-red-600 shrink-0 mt-0.5" />
              <div className="flex-1">
                <span className="font-semibold block">{isRtl ? 'فشل الرفع:' : 'Upload Failed:'}</span>
                <span>{error}</span>
              </div>
            </div>
          )}

          {fileValidationMessage && (
            <div className="p-3 rounded-lg bg-amber-50 border border-amber-200 text-amber-800 flex items-start gap-2">
              <AlertCircle className="w-4 h-4 text-amber-600 shrink-0 mt-0.5" />
              <span>{fileValidationMessage}</span>
            </div>
          )}

          {/* Select Document Container */}
          <div>
            <label className="block font-semibold text-zu-text mb-1">
              {isRtl ? 'وثيقة الدليل المرتبطة (Evidence Document):' : 'Evidence Document:'}
              <span className="text-red-500 ms-1">*</span>
            </label>
            {documents.length === 0 ? (
              <div className="p-2.5 rounded-lg bg-slate-50 border border-dashed border-slate-300 text-slate-500 text-center">
                {isRtl
                  ? 'لا توجد وثائق معرفة حالياً في هذه الوحدة. يرجى إنشاء وثيقة أولاً.'
                  : 'No documents defined for this unit. Please create one first.'}
              </div>
            ) : (
              <select
                value={selectedDocId}
                onChange={e => setSelectedDocId(e.target.value)}
                className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs font-medium focus:ring-1 focus:ring-zu-primary focus:outline-hidden"
                required
              >
                {documents.map(d => (
                  <option key={d.id} value={d.id}>
                    {d.documentCode} — {d.title} (الإصدار الحالي: {d.latestVersionNumber})
                  </option>
                ))}
              </select>
            )}
          </div>

          {/* File Picker */}
          {requirements.length > 0 && (
            <div>
              <label className="block font-semibold text-zu-text mb-1">
                {isRtl ? 'ربط مباشر بمتطلب الأيزو (اختياري):' : 'Link to ISO Requirement (Optional):'}
              </label>
              <select
                value={selectedRequirementId}
                onChange={e => setSelectedRequirementId(e.target.value)}
                className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs"
              >
                <option value="">{isRtl ? '-- بدون ربط فوري --' : '-- No immediate mapping --'}</option>
                {requirements.map(r => (
                  <option key={r.requirementId} value={r.requirementId}>
                    {r.requirementCode} — {isRtl ? r.descriptionAr.slice(0, 55) : r.descriptionEn.slice(0, 55)}
                  </option>
                ))}
              </select>
            </div>
          )}

          <div>
            <label className="block font-semibold text-zu-text mb-1">
              {isRtl ? 'الملف الرقمي للدليل:' : 'Evidence File:'}
              <span className="text-red-500 ms-1">*</span>
            </label>
            <div className="border border-dashed border-zu-border rounded-xl p-4 bg-zu-subtle/30 hover:bg-zu-subtle/60 transition-colors text-center cursor-pointer">
              <input
                type="file"
                id="evidence-file-input"
                onChange={handleFileChange}
                accept=".pdf,.docx,.xlsx,.png,.jpg,.jpeg"
                className="hidden"
                disabled={submitting}
              />
              <label htmlFor="evidence-file-input" className="cursor-pointer block">
                {selectedFile ? (
                  <div className="flex items-center justify-center gap-2 text-status-success font-medium">
                    <CheckCircle2 className="w-5 h-5 text-status-success shrink-0" />
                    <span className="font-mono text-xs" dir="ltr">{selectedFile.name}</span>
                    <span className="text-[10px] text-zu-text-muted">
                      ({(selectedFile.size / (1024 * 1024)).toFixed(2)} MB)
                    </span>
                  </div>
                ) : (
                  <div className="space-y-1">
                    <Upload className="w-6 h-6 text-zu-text-muted mx-auto mb-1" />
                    <p className="font-semibold text-zu-text">
                      {isRtl ? 'انقر لاختيار ملف من جهازك' : 'Click to choose file'}
                    </p>
                    <p className="text-[10px] text-zu-text-muted">
                      {isRtl
                        ? 'الأنواع المسموحة: PDF, Word (docx), Excel (xlsx), PNG, JPG (الحد الأقصى 15 MB)'
                        : 'Allowed: PDF, DOCX, XLSX, PNG, JPG (Max 15 MB)'}
                    </p>
                  </div>
                )}
              </label>
            </div>
          </div>

          {/* Revision Reason */}
          <div>
            <label className="block font-semibold text-zu-text mb-1">
              {isRtl ? 'مبرر الرفع والتعديل (Revision Reason):' : 'Revision Reason:'}
              <span className="text-red-500 ms-1">*</span>
            </label>
            <textarea
              value={revisionReason}
              onChange={e => setRevisionReason(e.target.value)}
              placeholder={
                isRtl
                  ? 'أدخل مبرر رفع هذه النسخة أو التحديث (مثال: تقديم دليل سياسة ضبط الجودة المعتمدة للعام الأكاديمي الحالي)'
                  : 'Enter revision justification (min 3 chars)'
              }
              rows={3}
              className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs font-medium focus:ring-1 focus:ring-zu-primary focus:outline-hidden"
              required
            />
            <span className="text-[10px] text-zu-text-muted block mt-0.5">
              {isRtl ? 'الحد الأدنى 3 أحرف طبقاً للضوابط المؤسسية' : 'Minimum 3 characters required'}
            </span>
          </div>

          <div className="flex items-center justify-end gap-2.5 pt-3 border-t border-zu-border/60">
            <button
              type="button"
              onClick={onClose}
              disabled={submitting}
              className="px-4 py-2 rounded-lg border border-zu-border text-zu-text hover:bg-slate-100 transition-colors font-medium"
            >
              {isRtl ? 'إلغاء' : 'Cancel'}
            </button>
            <button
              type="submit"
              disabled={submitting || !selectedFile || documents.length === 0}
              className="flex items-center gap-1.5 px-4 py-2 rounded-lg bg-amber-600 text-white font-semibold hover:bg-amber-700 transition-colors disabled:opacity-50 shadow-xs"
            >
              {submitting ? (
                <>
                  <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                  <span>{isRtl ? 'جاري الفحص والرفع...' : 'Validating & Uploading...'}</span>
                </>
              ) : (
                <>
                  <Upload className="w-3.5 h-3.5" />
                  <span>{isRtl ? 'رفع النسخة واعتمادها' : 'Upload Version'}</span>
                </>
              )}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
};
