import React, { useState } from 'react';
import { X, FilePlus, RefreshCw, AlertCircle } from 'lucide-react';
import { createEvidenceDocument } from '../../services/api';
import type { EvidenceDocumentDto } from '../../types/api';

interface CreateEvidenceDocumentModalProps {
  isOpen: boolean;
  onClose: () => void;
  onSuccess: (newDoc: EvidenceDocumentDto) => void;
  organizationalUnitId: string;
  organizationalUnitName: string;
  isRtl: boolean;
}

export const CreateEvidenceDocumentModal: React.FC<CreateEvidenceDocumentModalProps> = ({
  isOpen,
  onClose,
  onSuccess,
  organizationalUnitId,
  organizationalUnitName,
  isRtl,
}) => {
  const [documentCode, setDocumentCode] = useState<string>('');
  const [title, setTitle] = useState<string>('');
  const [category, setCategory] = useState<string>('سياسات وإجراءات');
  const [submitting, setSubmitting] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);

  if (!isOpen) return null;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    const cleanCode = documentCode.trim();
    const cleanTitle = title.trim();
    const cleanCategory = category.trim();

    if (!cleanCode || !cleanTitle || !cleanCategory) {
      setError(
        isRtl
          ? 'يرجى تعبئة كافة الحقول المطلوبة (رمز الوثيقة، العنوان، والتصنيف).'
          : 'Please complete all required fields (code, title, and category).'
      );
      return;
    }

    setSubmitting(true);
    setError(null);

    try {
      const created = await createEvidenceDocument({
        organizationalUnitId,
        documentCode: cleanCode,
        title: cleanTitle,
        category: cleanCategory,
      });

      onSuccess(created);
      onClose();
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : (isRtl ? 'فشل إنشاء وثيقة الدليل' : 'Failed to create document');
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
            <div className="p-2 bg-blue-100 rounded-lg text-zu-primary">
              <FilePlus className="w-5 h-5" />
            </div>
            <div>
              <h3 className="text-sm font-bold text-zu-text">
                {isRtl ? 'تعريف وثيقة دليل تدقيقي جديدة' : 'Define New Evidence Document'}
              </h3>
              <p className="text-xs text-zu-text-muted">
                {organizationalUnitName}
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
              <span>{error}</span>
            </div>
          )}

          <div>
            <label className="block font-semibold text-zu-text mb-1">
              {isRtl ? 'رمز الوثيقة المرجعي (Document Code):' : 'Document Code:'}
              <span className="text-red-500 ms-1">*</span>
            </label>
            <input
              type="text"
              value={documentCode}
              onChange={e => setDocumentCode(e.target.value)}
              placeholder={isRtl ? 'مثال: DOC-IT-SEC-01' : 'e.g. DOC-IT-SEC-01'}
              dir="ltr"
              className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs font-mono font-medium focus:ring-1 focus:ring-zu-primary focus:outline-hidden"
              required
            />
          </div>

          <div>
            <label className="block font-semibold text-zu-text mb-1">
              {isRtl ? 'عنوان الوثيقة الرسمي:' : 'Document Title:'}
              <span className="text-red-500 ms-1">*</span>
            </label>
            <input
              type="text"
              value={title}
              onChange={e => setTitle(e.target.value)}
              placeholder={isRtl ? 'مثال: دليل سياسات وإجراءات أمن المعلومات' : 'e.g. Information Security Policy Manual'}
              className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs font-medium focus:ring-1 focus:ring-zu-primary focus:outline-hidden"
              required
            />
          </div>

          <div>
            <label className="block font-semibold text-zu-text mb-1">
              {isRtl ? 'تصنيف الوثيقة (Category):' : 'Document Category:'}
              <span className="text-red-500 ms-1">*</span>
            </label>
            <select
              value={category}
              onChange={e => setCategory(e.target.value)}
              className="w-full p-2.5 rounded-lg border border-zu-border bg-white text-xs font-medium focus:ring-1 focus:ring-zu-primary focus:outline-hidden"
            >
              <option value="سياسات وإجراءات">{isRtl ? 'سياسات وإجراءات' : 'Policies & Procedures'}</option>
              <option value="أدلة ونماذج عمل">{isRtl ? 'أدلة ونماذج عمل' : 'Manuals & Templates'}</option>
              <option value="سجلات تشغيلية">{isRtl ? 'سجلات تشغيلية' : 'Operational Records'}</option>
              <option value="تقارير فنية">{isRtl ? 'تقارير فنية' : 'Technical Reports'}</option>
              <option value="محاضر اجتماعات">{isRtl ? 'محاضر اجتماعات' : 'Meeting Minutes'}</option>
            </select>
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
              disabled={submitting}
              className="flex items-center gap-1.5 px-4 py-2 rounded-lg bg-zu-primary text-white font-semibold hover:bg-zu-primary-dark transition-colors disabled:opacity-50 shadow-xs"
            >
              {submitting ? (
                <>
                  <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                  <span>{isRtl ? 'جاري الحفظ...' : 'Saving...'}</span>
                </>
              ) : (
                <>
                  <FilePlus className="w-3.5 h-3.5" />
                  <span>{isRtl ? 'حفظ الوثيقة' : 'Save Document'}</span>
                </>
              )}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
};

