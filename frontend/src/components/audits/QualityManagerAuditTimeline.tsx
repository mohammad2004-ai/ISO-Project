import React, { useState } from 'react';
import type { AuditTransitionHistory } from '../../types/api';
import {
  History,
  Clock,
  User,
  ArrowRight,
  ArrowLeft,
  ChevronDown,
  ChevronUp,
  Key,
  Hash,
  Copy,
  Check,
  CalendarCheck,
  ShieldCheck
} from 'lucide-react';

export interface QualityManagerAuditTimelineProps {
  transitions: AuditTransitionHistory[];
  getStatusBadge: (status: string) => { label: string; bg: string };
  isRtl: boolean;
}

export const QualityManagerAuditTimeline: React.FC<QualityManagerAuditTimelineProps> = ({
  transitions,
  getStatusBadge,
  isRtl,
}) => {
  const [expandedIds, setExpandedIds] = useState<Set<string>>(new Set());
  const [copiedKey, setCopiedKey] = useState<string | null>(null);

  // 13. Apply deterministic sorting: timestamp ascending, then transition ID as tie-breaker
  const sortedTransitions = [...transitions].sort((a, b) => {
    const timeA = new Date(a.transitionedAtUtc).getTime();
    const timeB = new Date(b.transitionedAtUtc).getTime();
    if (timeA !== timeB) {
      return timeA - timeB;
    }
    return a.id.localeCompare(b.id);
  });

  const toggleExpand = (id: string) => {
    setExpandedIds(prev => {
      const next = new Set(prev);
      if (next.has(id)) {
        next.delete(id);
      } else {
        next.add(id);
      }
      return next;
    });
  };

  const handleCopy = (text: string, keyId: string) => {
    navigator.clipboard.writeText(text);
    setCopiedKey(keyId);
    setTimeout(() => {
      setCopiedKey(null);
    }, 2000);
  };

  const ArrowIcon = isRtl ? ArrowLeft : ArrowRight;

  return (
    <div className="space-y-4">
      {/* Header bar */}
      <div className="flex items-center justify-between pb-2 border-b border-zu-border/70">
        <h4 className="font-bold text-zu-text text-xs flex items-center gap-1.5">
          <History className="w-4 h-4 text-zu-primary" />
          <span>{isRtl ? 'سجل حركات الحالة المعتمد (Interactive Visual Timeline):' : 'Interactive State Transitions Timeline:'}</span>
        </h4>
        <span className="text-[10px] font-mono font-semibold px-2 py-0.5 rounded-full bg-slate-100 text-slate-700 border border-slate-200">
          {sortedTransitions.length} {isRtl ? (sortedTransitions.length === 1 ? 'حركة موثقة' : 'حركات موثقة') : 'Events'}
        </span>
      </div>

      {/* 12. Empty history state */}
      {sortedTransitions.length === 0 ? (
        <div className="py-8 px-4 text-center border border-dashed border-zu-border rounded-xl bg-zu-subtle/40 space-y-2">
          <History className="w-8 h-8 text-zu-text-muted mx-auto" />
          <h4 className="text-xs font-bold text-zu-text">
            {isRtl ? 'لا توجد حركات مسجلة' : 'No Transitions Recorded'}
          </h4>
          <p className="text-[11px] text-zu-text-muted max-w-sm mx-auto">
            {isRtl
              ? 'لم يتم تسجيل أي انتقال في سجل الحركات لهذا التدقيق حتى الآن.'
              : 'No state transitions have been logged for this audit yet.'}
          </p>
        </div>
      ) : (
        <div className="relative pt-2">
          {/* Vertical connecting line */}
          <div
            className={`absolute top-4 bottom-4 w-0.5 bg-slate-200 ${
              isRtl ? 'right-[19px]' : 'left-[19px]'
            }`}
          />

          {/* Timeline Nodes */}
          <div className="space-y-4">
            {sortedTransitions.map((t, idx) => {
              // 4. Represent FromStatus = "None" as the initial audit creation/scheduling event
              const isGenesis = t.fromStatus === 'None' || !t.fromStatus;
              const fromBadge = isGenesis
                ? { label: isRtl ? 'إنشاء التدقيق' : 'Genesis', bg: 'bg-slate-100 text-slate-700 border-slate-300' }
                : getStatusBadge(t.fromStatus);
              const toBadge = getStatusBadge(t.toStatus);
              const isExpanded = expandedIds.has(t.id);

              return (
                <div key={t.id} className="relative flex items-start gap-3.5 text-xs">
                  {/* Node icon circle */}
                  <div
                    className={`w-10 h-10 rounded-full flex items-center justify-center font-bold text-xs z-10 shrink-0 border-2 bg-white shadow-xs ${
                      isGenesis
                        ? 'border-blue-500 text-blue-700 bg-blue-50/50'
                        : 'border-zu-primary text-zu-primary'
                    }`}
                  >
                    {isGenesis ? (
                      <CalendarCheck className="w-4 h-4 text-blue-600" />
                    ) : (
                      <span className="font-mono text-[11px]">{idx + 1}</span>
                    )}
                  </div>

                  {/* Transition Card */}
                  <div className="flex-1 p-3.5 rounded-xl border border-zu-border bg-white shadow-xs hover:border-zu-primary/40 transition-all space-y-2.5">
                    {/* Header: Transition Path & Timestamp */}
                    <div className="flex flex-wrap items-center justify-between gap-2 border-b border-zu-border/50 pb-2">
                      <div className="flex items-center gap-1.5 flex-wrap">
                        {isGenesis ? (
                          <div className="flex items-center gap-1.5">
                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold bg-blue-50 text-blue-800 border border-blue-200">
                              <ShieldCheck className="w-3 h-3 text-blue-600" />
                              {isRtl ? 'حدث الإنشاء الأولي' : 'Genesis Creation'}
                            </span>
                            <ArrowIcon className="w-3 h-3 text-slate-400" />
                            <span className={`px-2 py-0.5 rounded-full text-[10px] font-semibold border ${toBadge.bg}`}>
                              {toBadge.label}
                            </span>
                          </div>
                        ) : (
                          <div className="flex items-center gap-1.5">
                            <span className={`px-2 py-0.5 rounded-full text-[10px] font-semibold border ${fromBadge.bg}`}>
                              {fromBadge.label}
                            </span>
                            <ArrowIcon className="w-3 h-3 text-slate-400" />
                            <span className={`px-2 py-0.5 rounded-full text-[10px] font-semibold border ${toBadge.bg}`}>
                              {toBadge.label}
                            </span>
                          </div>
                        )}
                      </div>

                      {/* 6. UTC Timestamp formatted to locale */}
                      <div className="flex items-center gap-1 text-[11px] text-zu-text-muted font-mono" dir="ltr">
                        <Clock className="w-3 h-3 text-slate-400" />
                        <span>
                          {new Date(t.transitionedAtUtc).toLocaleString(isRtl ? 'ar-JO' : 'en-US', {
                            year: 'numeric',
                            month: 'short',
                            day: 'numeric',
                            hour: '2-digit',
                            minute: '2-digit',
                            second: '2-digit',
                          })}
                        </span>
                      </div>
                    </div>

                    {/* Actor Information */}
                    {/* 7. Show TriggeredByNameAr exactly as returned, never invent an English actor name */}
                    <div className="flex items-center gap-1.5 text-[11px] text-zu-text">
                      <User className="w-3.5 h-3.5 text-zu-text-muted shrink-0" />
                      <span className="text-zu-text-muted">{isRtl ? 'المسؤول المُنفّذ:' : 'Triggered by:'}</span>
                      <span className="font-semibold text-zu-text">
                        {t.triggeredByNameAr ? t.triggeredByNameAr : (isRtl ? 'غير محدد' : 'Unspecified')}
                      </span>
                    </div>

                    {/* 8. Reason / Comment */}
                    <div className="bg-slate-50/80 p-2.5 rounded-lg border border-slate-100 text-[11px] text-zu-text leading-relaxed">
                      <span className="text-[10px] font-bold text-zu-text-muted block mb-0.5">
                        {isRtl ? 'مبرر الحركة:' : 'Reason / Note:'}
                      </span>
                      {t.reason ? (
                        <span>{t.reason}</span>
                      ) : (
                        <span className="text-zu-text-muted/70 italic">
                          {isRtl ? 'لم يُسجل مبرر لهذه الحركة' : 'No reason recorded for this transition'}
                        </span>
                      )}
                    </div>

                    {/* 9. Expandable technical details (Idempotency Key & Transition GUID) */}
                    <div className="pt-1 border-t border-zu-border/40 flex items-center justify-between">
                      <button
                        onClick={() => toggleExpand(t.id)}
                        className="flex items-center gap-1 text-[10px] font-semibold text-zu-primary hover:text-zu-primary-dark transition-colors py-0.5"
                        aria-expanded={isExpanded}
                      >
                        {isExpanded ? <ChevronUp className="w-3 h-3" /> : <ChevronDown className="w-3 h-3" />}
                        <span>
                          {isExpanded
                            ? (isRtl ? 'إخفاء التفاصيل التقنية' : 'Hide Technical Details')
                            : (isRtl ? 'عرض التفاصيل التقنية' : 'Show Technical Details')}
                        </span>
                      </button>

                      <span className="text-[10px] text-zu-text-muted/70 font-mono" dir="ltr">
                        #{idx + 1}
                      </span>
                    </div>

                    {/* Technical Details Panel */}
                    {isExpanded && (
                      <div className="p-2.5 rounded-lg bg-slate-100/70 border border-slate-200/80 space-y-2 mt-1 animate-in fade-in duration-100">
                        {/* Idempotency Key */}
                        <div>
                          <span className="text-[10px] font-bold text-zu-text-muted flex items-center gap-1 mb-1">
                            <Key className="w-3 h-3 text-slate-500" />
                            <span>{isRtl ? 'مفتاح منع التكرار (Idempotency Key):' : 'Idempotency Key:'}</span>
                          </span>
                          <div className="flex items-center gap-1.5 bg-white p-1 rounded border border-slate-200">
                            <span className="font-mono text-[10px] text-slate-700 flex-1 truncate select-all" dir="ltr">
                              {t.idempotencyKey || '—'}
                            </span>
                            {t.idempotencyKey && (
                              <button
                                onClick={() => handleCopy(t.idempotencyKey, `idem-${t.id}`)}
                                className="p-1 text-slate-500 hover:text-zu-primary rounded hover:bg-slate-100 transition-colors shrink-0"
                                title={isRtl ? 'نسخ مفتاح التكرار' : 'Copy Idempotency Key'}
                              >
                                {copiedKey === `idem-${t.id}` ? (
                                  <Check className="w-3 h-3 text-status-success" />
                                ) : (
                                  <Copy className="w-3 h-3" />
                                )}
                              </button>
                            )}
                          </div>
                        </div>

                        {/* Transition ID */}
                        <div>
                          <span className="text-[10px] font-bold text-zu-text-muted flex items-center gap-1 mb-1">
                            <Hash className="w-3 h-3 text-slate-500" />
                            <span>{isRtl ? 'معرّف الحركة المرجعي (Transition ID):' : 'Transition ID:'}</span>
                          </span>
                          <div className="flex items-center gap-1.5 bg-white p-1 rounded border border-slate-200">
                            <span className="font-mono text-[10px] text-slate-700 flex-1 truncate select-all" dir="ltr">
                              {t.id}
                            </span>
                            <button
                              onClick={() => handleCopy(t.id, `trans-${t.id}`)}
                              className="p-1 text-slate-500 hover:text-zu-primary rounded hover:bg-slate-100 transition-colors shrink-0"
                              title={isRtl ? 'نسخ معرف الحركة' : 'Copy Transition ID'}
                            >
                              {copiedKey === `trans-${t.id}` ? (
                                <Check className="w-3 h-3 text-status-success" />
                              ) : (
                                <Copy className="w-3 h-3" />
                              )}
                            </button>
                          </div>
                        </div>
                      </div>
                    )}
                  </div>
                </div>
              );
            })}
          </div>
        </div>
      )}
    </div>
  );
};

