import { useEffect, useState, useRef } from 'react';
import { 
  fetchHealth, 
  fetchDashboardMetrics, 
  fetchOrganizationalUnits, 
  fetchCandidateUsers, 
  fetchStandards, 
  fetchAudits, 
  fetchAuditById, 
  createAudit, 
  fetchAuditCycles, 
  logout, 
  getAuthToken, 
  getCurrentUser
} from './services/api';
import type { 
  HealthStatus, 
  DashboardMetrics, 
  UrgentActionItem, 
  OrganizationalUnit, 
  CandidateUser, 
  IsoStandard, 
  AuditCycle, 
  AuditItem, 
  AuditDetail, 
  UserProfile
} from './types/api';
import { LoginPage } from './components/auth/LoginPage';
import { ScheduleAuditModal } from './components/modals/ScheduleAuditModal';
import { PromoteAuditModal } from './components/modals/PromoteAuditModal';
import { StartEvidenceCollectionModal } from './components/modals/StartEvidenceCollectionModal';
import { QualityManagerAuditList } from './components/audits/QualityManagerAuditList';
import { QualityManagerAuditDetails } from './components/audits/QualityManagerAuditDetails';
import { QualityManagerAuditTimeline } from './components/audits/QualityManagerAuditTimeline';
import { EvidenceWorkspaceModal } from './components/evidence/EvidenceWorkspaceModal';
import { PolicyManagerView } from './components/policies/PolicyManagerView';
import { AiReviewPanelModal } from './components/audits/AiReviewPanelModal';
import { AuditTransitionModal } from './components/audits/AuditTransitionModal';
import { AuditReportModal } from './components/audits/AuditReportModal';
import { StandardsCatalogView } from './components/standards/StandardsCatalogView';
import { HealthCenterSubmissionsWorkspace } from './components/submissions/HealthCenterSubmissionsWorkspace';
import { HealthCenterRequirementsGuide } from './components/submissions/HealthCenterRequirementsGuide';
import { QmIncomingSubmissionsView } from './components/submissions/QmIncomingSubmissionsView';
import { HealthCenterRepSection } from './components/officers/HealthCenterRepSection';
import { QualityOfficerSection } from './components/officers/QualityOfficerSection';
import { AuditScopeModal } from './components/audits/AuditScopeModal';
import { AuditChecklistModal } from './components/audits/AuditChecklistModal';
import { AuditFindingsCapModal } from './components/audits/AuditFindingsCapModal';
import { V2EntityWorkspace } from './entities/V2EntityWorkspace';
import { isOperationalEntityUnit } from './entities/entityExperiences';
import { 
  Building2, 
  CheckCircle2, 
  AlertCircle, 
  Clock, 
  FileText, 
  ShieldCheck, 
  RefreshCw, 
  Globe, 
  Plus, 
  Database, 
  UserCheck, 
  Users,
  X, 
  ClipboardList,
  LogOut,
  BookOpen,
  ListTree,
  LayoutList,
  Inbox
} from 'lucide-react';

export default function App() {
  const [lang, setLang] = useState<'ar' | 'en'>('ar');
  const [health, setHealth] = useState<HealthStatus | null>(null);
  const [metrics, setMetrics] = useState<DashboardMetrics | null>(null);
  const [units, setUnits] = useState<OrganizationalUnit[]>([]);
  const [candidates, setCandidates] = useState<CandidateUser[]>([]);
  const [standards, setStandards] = useState<IsoStandard[]>([]);
  const [audits, setAudits] = useState<AuditItem[]>([]);
  const [auditCycles, setAuditCycles] = useState<AuditCycle[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);
  const [activeTab, setActiveTab] = useState<'dashboard' | 'audits' | 'submissions' | 'standards' | 'policies' | 'officers' | 'quality-officers' | 'units' | 'v2-entities'>('dashboard');
  const [unitsViewMode, setUnitsViewMode] = useState<'tree' | 'table'>('tree');

  // Multi-Unit & Criteria Filtering State (Server-Side)
  const [filterUnitId, setFilterUnitId] = useState<string>('');
  const [filterStatus, setFilterStatus] = useState<string>('');
  const [filterStandardId, setFilterStandardId] = useState<string>('');
  const [loadingAudits, setLoadingAudits] = useState<boolean>(false);
  const auditsEpochRef = useRef<number>(0);

  // Audit Scheduling Modal State
  const [schedulingModalOpen, setSchedulingModalOpen] = useState<boolean>(false);
  const [schedCycleId, setSchedCycleId] = useState<string>('');
  const [schedUnitId, setSchedUnitId] = useState<string>('');
  const [schedStandardId, setSchedStandardId] = useState<string>('');
  const [schedStartDate, setSchedStartDate] = useState<string>('');
  const [schedEndDate, setSchedEndDate] = useState<string>('');
  const [schedAuditorId, setSchedAuditorId] = useState<string>('');
  const [schedScope, setSchedScope] = useState<string>('');
  const [schedSubmitting, setSchedSubmitting] = useState<boolean>(false);
  const [schedError, setSchedError] = useState<string | null>(null);

  // Audit Detail Modal State (Transitions)
  const [selectedAuditDetail, setSelectedAuditDetail] = useState<AuditDetail | null>(null);

  // Audit Promotion Modal State (T-01: Draft -> Ready)
  const [auditToPromote, setAuditToPromote] = useState<AuditItem | null>(null);

  // Start Evidence Collection Modal State (T-02: Ready -> EvidenceCollection)
  const [auditToStartEvidence, setAuditToStartEvidence] = useState<AuditItem | null>(null);

  // Evidence Workspace Modal State (Stage 6.3.1.2)
  const [activeAuditForEvidence, setActiveAuditForEvidence] = useState<AuditItem | null>(null);

  // V1 Lifecycle Transitions (T-03, T-04, T-07, T-10), Scope, Findings/CAP, AI Advisory & Official Report Modals
  const [auditToTransition, setAuditToTransition] = useState<AuditItem | null>(null);
  const [auditForScope, setAuditForScope] = useState<AuditItem | null>(null);
  const [auditForChecklist, setAuditForChecklist] = useState<AuditItem | null>(null);
  const [auditForFindings, setAuditForFindings] = useState<AuditItem | null>(null);
  const [auditForAiReview, setAuditForAiReview] = useState<AuditItem | null>(null);
  const [auditForReport, setAuditForReport] = useState<AuditItem | null>(null);

  // Quality Manager Comprehensive Audit Details Modal State
  const [activeDetailsAudit, setActiveDetailsAudit] = useState<AuditDetail | null>(null);
  const [loadingAuditId, setLoadingAuditId] = useState<string | null>(null);
  const isDetailsLoadingRef = useRef<boolean>(false);

  // Authentication & Path Routing State
  const isHealthCenterGuidePath = (pathname: string) =>
    pathname === '/health-center/requirements-guide' || pathname === '/requirements-guide';

  const [currentUser, setCurrentUser] = useState<UserProfile | null>(() => getCurrentUser());
  const [currentPath, setCurrentPath] = useState<string>(() => {
    if (typeof window !== 'undefined') {
      return window.location.pathname;
    }
    return '/';
  });
  const [hcActiveTab, setHcActiveTab] = useState<'submissions' | 'guide'>(() => {
    if (typeof window !== 'undefined' && isHealthCenterGuidePath(window.location.pathname)) {
      return 'guide';
    }
    return 'submissions';
  });

  const isRtl = lang === 'ar';

  useEffect(() => {
    const handlePopState = () => {
      const nextPath = window.location.pathname;
      setCurrentPath(nextPath);
      setHcActiveTab(isHealthCenterGuidePath(nextPath) ? 'guide' : 'submissions');
    };
    window.addEventListener('popstate', handlePopState);
    return () => window.removeEventListener('popstate', handlePopState);
  }, []);

  const navigateHcTab = (tab: 'submissions' | 'guide') => {
    setHcActiveTab(tab);
    const nextPath = tab === 'guide' ? '/health-center/requirements-guide' : '/';
    if (typeof window !== 'undefined') {
      window.history.pushState({}, '', nextPath);
    }
    setCurrentPath(nextPath);
  };

  const handleLoginSuccess = async (user: UserProfile) => {
    setCurrentUser(user);
    setHcActiveTab('submissions');
    if (typeof window !== 'undefined') {
      window.history.pushState({}, '', '/');
    }
    setCurrentPath('/');
    await loadData(undefined, undefined, undefined, user);
  };

  const handleLogout = () => {
    logout();
    setCurrentUser(null);
    setHcActiveTab('submissions');
    if (typeof window !== 'undefined') {
      window.history.pushState({}, '', '/login');
    }
    setCurrentPath('/login');
  };

  const loadData = async (
    unitId = filterUnitId,
    status = filterStatus,
    standardId = filterStandardId,
    userOverride: UserProfile | null = currentUser
  ) => {
    const opEpoch = ++auditsEpochRef.current;
    setLoading(true);
    setError(null);
    try {
      const h = await fetchHealth().catch(err => ({ status: 'Error', database: 'Disconnected', error: err.message } as HealthStatus));
      setHealth(h);

      if (!getAuthToken()) {
        setMetrics(null);
        setUnits([]);
        setCandidates([]);
        setStandards([]);
        setAudits([]);
        setAuditCycles([]);
        return;
      }

      const activeRoles = userOverride?.roles ?? [];
      const isQm = activeRoles.includes('ROLE_QUALITY_MANAGER');

      if (!isQm) {
        setMetrics(null);
        setUnits([]);
        setCandidates([]);
        setStandards([]);
        setAudits([]);
        setAuditCycles([]);
        return;
      }

      const [m, u, s, a, cycles] = await Promise.all([
        fetchDashboardMetrics().catch(() => null),
        fetchOrganizationalUnits().catch(() => []),
        fetchStandards().catch(() => []),
        fetchAudits({
          unitId: unitId || undefined,
          status: status || undefined,
          standardId: standardId || undefined
        }).catch(() => []),
        fetchAuditCycles().catch(() => [])
      ]);
      const fallbackCandidateUnitId =
        schedUnitId ||
        u.find(unit => unit.code === 'HEALTH_CENTER')?.id ||
        u[0]?.id ||
        '';
      const c = fallbackCandidateUnitId
        ? await fetchCandidateUsers(fallbackCandidateUnitId).catch(() => [])
        : [];
      setUnits(u);
      setCandidates(c);
      setStandards(s);
      setAuditCycles(cycles);
      if (opEpoch === auditsEpochRef.current) {
        setMetrics(m);
        setAudits(a);
      }
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : 'فشل الاتصال بالخادم';
      setError(msg);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData();
  }, []);

  const toggleLanguage = () => {
    const nextLang = lang === 'ar' ? 'en' : 'ar';
    setLang(nextLang);
    document.documentElement.dir = nextLang === 'ar' ? 'rtl' : 'ltr';
    document.documentElement.lang = nextLang;
  };

  // Filter handlers querying PostgreSQL directly via API
  const applyFilters = async (unitId: string, status: string, standardId: string) => {
    const opEpoch = ++auditsEpochRef.current;
    setLoadingAudits(true);
    try {
      const filtered = await fetchAudits({
        unitId: unitId || undefined,
        status: status || undefined,
        standardId: standardId || undefined
      });
      if (opEpoch === auditsEpochRef.current) {
        setAudits(filtered);
      }
    } catch (err: unknown) {
      console.error(err);
      alert(isRtl ? 'تعذر استرجاع عمليات التدقيق المصفاة من الخادم' : 'Failed to query filtered audits from server');
    } finally {
      setLoadingAudits(false);
    }
  };

  const handleUnitFilterChange = async (unitId: string) => {
    setFilterUnitId(unitId);
    await applyFilters(unitId, filterStatus, filterStandardId);
  };

  const handleStatusFilterChange = async (status: string) => {
    setFilterStatus(status);
    await applyFilters(filterUnitId, status, filterStandardId);
  };

  const handleStandardFilterChange = async (standardId: string) => {
    setFilterStandardId(standardId);
    await applyFilters(filterUnitId, filterStatus, standardId);
  };

  const handleResetFilters = async () => {
    setFilterUnitId('');
    setFilterStatus('');
    setFilterStandardId('');
    await applyFilters('', '', '');
  };

  const handleDrilldownFromDashboard = async (statusKey: string) => {
    setActiveTab('audits');
    setFilterStatus(statusKey);
    await applyFilters(filterUnitId, statusKey, filterStandardId);
  };

  // Audit Scheduling handlers
  const openScheduleModal = (preselectedUnitId?: string) => {
    const activeCycle = auditCycles.find(c => c.isActive) || (auditCycles.length > 0 ? auditCycles[0] : null);
    setSchedCycleId(activeCycle ? activeCycle.id : '');
    const healthCenterUnit = units.find(u => u.code === 'HEALTH_CENTER');
    const resolvedUnitId = preselectedUnitId && units.some(u => u.id === preselectedUnitId)
      ? preselectedUnitId
      : (healthCenterUnit ? healthCenterUnit.id : (units.length > 0 ? units[0].id : ''));
    setSchedUnitId(resolvedUnitId);
    setSchedStandardId(standards.length > 0 ? standards[0].id : '');
    const today = new Date();
    const nextWeek = new Date();
    nextWeek.setDate(today.getDate() + 7);
    const twoWeeks = new Date();
    twoWeeks.setDate(today.getDate() + 14);

    setSchedStartDate(nextWeek.toISOString().split('T')[0]);
    setSchedEndDate(twoWeeks.toISOString().split('T')[0]);
    setSchedAuditorId(candidates.length > 0 ? candidates[0].id : '');
    setSchedScope('');
    setSchedError(null);
    setSchedulingModalOpen(true);
  };

  const handleScheduleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!schedCycleId || !schedUnitId || !schedStandardId || !schedStartDate || !schedEndDate) {
      setSchedError(isRtl ? 'يرجى اختيار دورة التدقيق وتعبئة جميع الحقول المطلوبة' : 'Please select an audit cycle and fill all required fields');
      return;
    }

    if (new Date(schedEndDate) < new Date(schedStartDate)) {
      setSchedError(isRtl ? 'تاريخ النهاية لا يمكن أن يسبق تاريخ البدء' : 'End date cannot precede start date');
      return;
    }

    setSchedSubmitting(true);
    setSchedError(null);

    try {
      const idempotencyKey = `AUDIT_${schedUnitId}_${schedStandardId}_${Date.now()}_${Math.random().toString(36).substring(2, 7)}`;
      await createAudit({
        auditCycleId: schedCycleId,
        organizationalUnitId: schedUnitId,
        isoStandardId: schedStandardId,
        startDate: schedStartDate,
        endDate: schedEndDate,
        leadAuditorUserId: schedAuditorId || undefined,
        scopeDescription: schedScope.trim() || undefined,
        idempotencyKey
      });

      setSchedulingModalOpen(false);
      // Real-time deep synchronization of metrics and audits
      await loadData();
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : 'فشل جدولة عملية التدقيق';
      setSchedError(msg);
    } finally {
      setSchedSubmitting(false);
    }
  };

  const openAuditDetails = async (auditId: string) => {
    try {
      const detail = await fetchAuditById(auditId);
      setSelectedAuditDetail(detail);
    } catch (err: unknown) {
      console.error(err);
      alert(isRtl ? 'تعذر تحميل تفاصيل عملية التدقيق' : 'Failed to load audit details');
    }
  };

  const openAuditFullDetails = async (auditId: string) => {
    // Synchronous concurrency guard: reject duplicate or concurrent requests immediately
    if (!auditId || isDetailsLoadingRef.current) return;
    isDetailsLoadingRef.current = true;
    setSelectedAuditDetail(null);
    setActiveDetailsAudit(null);
    setLoadingAuditId(auditId);

    try {
      const detail = await fetchAuditById(auditId);
      setActiveDetailsAudit(detail);
    } catch (err: unknown) {
      console.error(err);
      alert(isRtl ? 'تعذر تحميل تفاصيل عملية التدقيق' : 'Failed to load audit details');
    } finally {
      isDetailsLoadingRef.current = false;
      setLoadingAuditId(null);
    }
  };

  const handleUrgentReview = async (item: UrgentActionItem) => {
    if (!item?.auditId) return;
    await openAuditFullDetails(item.auditId);
  };

  const isQualityManager = currentUser?.roles.includes('ROLE_QUALITY_MANAGER') ?? false;
  const isHealthCenterRep =
    (currentUser?.roles.includes('ROLE_HEALTH_CENTER_REP') ||
      currentUser?.roles.includes('ROLE_UNIT_REPRESENTATIVE')) ??
    false;
  const isPureHealthCenterRep = isHealthCenterRep && !isQualityManager;
  const isOperationalV1User = isQualityManager || isPureHealthCenterRep;

  const handlePromoteSuccess = async (updatedAudit: AuditDetail) => {
    const opEpoch = ++auditsEpochRef.current;
    // 1. Authoritative update of matching audit in list state
    setAudits(prev =>
      prev.map(a =>
        a.id === updatedAudit.id
          ? {
              ...a,
              currentStatus: updatedAudit.currentStatus,
              leadAuditorUserId: updatedAudit.leadAuditorUserId,
              leadAuditorNameAr: updatedAudit.leadAuditorNameAr,
              leadAuditorEmail: updatedAudit.leadAuditorEmail,
            }
          : a
      )
    );

    // 2. Synchronize timeline if it is currently open for this audit
    setSelectedAuditDetail(prev => {
      if (prev && prev.id === updatedAudit.id) {
        return updatedAudit;
      }
      return prev;
    });

    // 3. Synchronize comprehensive details modal if currently open for this audit
    setActiveDetailsAudit(prev => {
      if (prev && prev.id === updatedAudit.id) {
        return updatedAudit;
      }
      return prev;
    });

    // 4. Background refresh of audits list and dashboard metrics
    try {
      const refreshedAudits = await fetchAudits({
        unitId: filterUnitId || undefined,
        standardId: filterStandardId || undefined,
        status: filterStatus || undefined,
      });
      const refreshedMetrics = await fetchDashboardMetrics();
      if (opEpoch === auditsEpochRef.current) {
        setAudits(refreshedAudits);
        setMetrics(refreshedMetrics);
      }
    } catch (err) {
      console.error('Silent refresh failed after promotion:', err);
    }
  };

  const handleStartEvidenceCollectionSuccess = async (updatedAudit: AuditDetail) => {
    const opEpoch = ++auditsEpochRef.current;
    // 1. Authoritative update of matching audit in list state
    setAudits(prev =>
      prev.map(a =>
        a.id === updatedAudit.id
          ? {
              ...a,
              currentStatus: updatedAudit.currentStatus,
              leadAuditorUserId: updatedAudit.leadAuditorUserId,
              leadAuditorNameAr: updatedAudit.leadAuditorNameAr,
              leadAuditorEmail: updatedAudit.leadAuditorEmail,
            }
          : a
      )
    );

    // 2. Synchronize timeline if it is currently open for this audit
    setSelectedAuditDetail(prev => {
      if (prev && prev.id === updatedAudit.id) {
        return updatedAudit;
      }
      return prev;
    });

    // 3. Synchronize comprehensive details modal if currently open for this audit
    setActiveDetailsAudit(prev => {
      if (prev && prev.id === updatedAudit.id) {
        return updatedAudit;
      }
      return prev;
    });

    // 4. Background refresh of audits list and dashboard metrics
    try {
      const refreshedAudits = await fetchAudits({
        unitId: filterUnitId || undefined,
        standardId: filterStandardId || undefined,
        status: filterStatus || undefined,
      });
      const refreshedMetrics = await fetchDashboardMetrics();
      if (opEpoch === auditsEpochRef.current) {
        setAudits(refreshedAudits);
        setMetrics(refreshedMetrics);
      }
    } catch (err) {
      console.error('Silent refresh failed after starting evidence collection:', err);
    }
  };

  const getStatusBadge = (status: string) => {
    switch (status) {
      case 'Draft':
        return { label: isRtl ? 'مسودة' : 'Draft', bg: 'bg-slate-100 text-slate-700 border-slate-200' };
      case 'Ready':
        return { label: isRtl ? 'جاهز للبدء' : 'Ready', bg: 'bg-blue-100 text-blue-800 border-blue-200' };
      case 'EvidenceCollection':
        return { label: isRtl ? 'جمع الأدلة' : 'Evidence Collection', bg: 'bg-amber-100 text-amber-800 border-amber-200' };
      case 'Assessment':
        return { label: isRtl ? 'التقييم الميداني' : 'Assessment', bg: 'bg-indigo-100 text-indigo-800 border-indigo-200' };
      case 'QualityReview':
        return { label: isRtl ? 'مراجعة الجودة' : 'Quality Review', bg: 'bg-purple-100 text-purple-800 border-purple-200' };
      case 'CapPlanRequired':
      case 'CAPPlanRequired':
        return { label: isRtl ? 'خطة تصحيحية مطلوبة' : 'CAP Plan Required', bg: 'bg-orange-100 text-orange-800 border-orange-200' };
      case 'CorrectiveActions':
        return { label: isRtl ? 'إجراءات تصحيحية' : 'Corrective Actions', bg: 'bg-rose-100 text-rose-800 border-rose-200' };
      case 'ReadyForClosure':
        return { label: isRtl ? 'جاهز للإغلاق' : 'Ready For Closure', bg: 'bg-teal-100 text-teal-800 border-teal-200' };
      case 'Closed':
        return { label: isRtl ? 'مغلق ومعتمد' : 'Closed', bg: 'bg-green-100 text-green-800 border-green-200' };
      default:
        return { label: status, bg: 'bg-slate-100 text-slate-700 border-slate-200' };
    }
  };

  const hasActiveFilters = Boolean(filterUnitId || filterStatus || filterStandardId);

  // Dedicated Standalone Login Page Route (or when not authenticated)
  if (!currentUser || currentPath === '/login') {
    return (
      <LoginPage
        lang={lang}
        onToggleLanguage={toggleLanguage}
        onLoginSuccess={handleLoginSuccess}
      />
    );
  }

  return (
    <div className={`min-h-screen bg-zu-canvas flex flex-col ${isRtl ? 'font-arabic' : 'font-sans'}`}>
      {/* 1. Header with Dev Quality Manager Identity and Live DB Pill */}
      <header className="bg-white border-b border-zu-border px-6 py-3.5 shadow-sm sticky top-0 z-40">
        <div className="max-w-7xl mx-auto flex items-center justify-between">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-lg bg-zu-primary flex items-center justify-center text-white font-bold text-lg shadow-sm">
              ZU
            </div>
            <div>
              <h1 className="text-base font-bold text-zu-text leading-tight">
                {isRtl ? 'جامعة الزرقاء — نظام إدارة الجودة المؤسسي' : 'Zarqa University — Institutional QMS'}
              </h1>
              <p className="text-xs text-zu-text-muted">
                {isRtl ? 'عمادة التطوير الأكاديمي وضمان الجودة' : 'Deanship of Academic Development & Quality Assurance'}
              </p>
            </div>
          </div>

          <div className="flex items-center gap-4">
            {/* Live Database Status Indicator */}
            <div className="flex items-center gap-1.5 px-3 py-1 rounded-full text-xs font-medium border bg-white shadow-xs">
              <Database className="w-3.5 h-3.5 text-zu-text-muted" />
              <span className={`w-2 h-2 rounded-full ${health?.database === 'Connected' ? 'bg-status-success animate-pulse' : 'bg-status-danger'}`} />
              <span className="text-zu-text-muted">
                {health?.database === 'Connected' ? (isRtl ? 'قاعدة البيانات متصلة' : 'DB Connected') : (isRtl ? 'قاعدة البيانات غير متصلة' : 'DB Offline')}
              </span>
            </div>

            {/* Authenticated User Identity Pill */}
            <div className="flex items-center gap-2.5 bg-blue-50/80 border border-blue-200 px-3 py-1.5 rounded-lg text-xs">
              <span className="w-2 h-2 rounded-full bg-zu-primary" />
              <div className="flex flex-col text-start">
                <span className="font-bold text-zu-text leading-tight">
                  {isRtl ? currentUser.fullNameAr : currentUser.fullNameEn}
                  {currentUser.employeeNumber && (
                    <span className="font-mono text-[10px] text-zu-text-muted ms-1.5" dir="ltr">
                      #{currentUser.employeeNumber}
                    </span>
                  )}
                </span>
                <span className="text-[10px] text-zu-primary font-medium">
                  {currentUser.roles.includes('ROLE_QUALITY_MANAGER')
                    ? (isRtl ? 'مدير الجودة' : 'Quality Manager')
                    : currentUser.roles.includes('ROLE_HEALTH_CENTER_REP')
                      ? (isRtl ? 'المكلّف برفع تقارير المركز الصحي' : 'Health Center Submission Officer')
                      : currentUser.roles.includes('ROLE_LEAD_AUDITOR')
                        ? (isRtl ? 'المدقق الرئيس — خارج نطاق V1' : 'Lead Auditor — Out of V1 Scope')
                        : (isRtl
                            ? 'مسؤول جودة — خارج نطاق V1'
                            : 'Quality Officer — Out of V1 Scope')}
                </span>
              </div>
              <button
                onClick={handleLogout}
                className="flex items-center gap-1 text-red-600 hover:text-red-800 hover:bg-red-100/70 p-1.5 rounded-md ms-1.5 transition-colors text-[11px] font-semibold"
                title={isRtl ? 'تسجيل الخروج' : 'Sign Out'}
              >
                <LogOut className="w-3.5 h-3.5" />
                <span className="hidden sm:inline">{isRtl ? 'خروج' : 'Logout'}</span>
              </button>
            </div>

            {/* Language Switcher */}
            <button
              onClick={toggleLanguage}
              className="flex items-center gap-1.5 px-3 py-1.5 rounded-md border border-zu-border text-xs font-medium hover:bg-zu-subtle transition-colors"
              title="تبديل اللغة / Toggle Language"
            >
              <Globe className="w-3.5 h-3.5" />
              <span>{lang === 'ar' ? 'English' : 'العربية'}</span>
            </button>
          </div>
        </div>
      </header>

      {/* 2. Top Navigation Tabs */}
      <nav className="bg-white border-b border-zu-border px-6">
        <div className="max-w-7xl mx-auto flex items-center justify-between">
          {!isOperationalV1User ? (
            <div className="flex items-center gap-2 py-3 text-sm font-semibold text-amber-800">
              <AlertCircle className="w-4 h-4 text-amber-600" />
              <span>{isRtl ? 'حساب خارج نطاق التشغيل V1' : 'Account Outside V1 Scope'}</span>
            </div>
          ) : isPureHealthCenterRep ? (
            <div className="flex gap-2 overflow-x-auto">
              <button
                type="button"
                data-testid="hc-nav-submissions-tab"
                onClick={() => navigateHcTab('submissions')}
                className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                  hcActiveTab === 'submissions'
                    ? 'border-sky-700 text-sky-800'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <Inbox className="w-4 h-4" />
                <span>{isRtl ? 'بوابة تسليمات المركز الصحي' : 'Health Center Submissions Portal'}</span>
              </button>

              <button
                type="button"
                data-testid="hc-nav-guide-tab"
                onClick={() => navigateHcTab('guide')}
                className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                  hcActiveTab === 'guide'
                    ? 'border-sky-700 text-sky-800'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <BookOpen className="w-4 h-4" />
                <span>{isRtl ? 'دليل المتطلبات والأدلة' : 'Requirements & Evidence Guide'}</span>
              </button>
            </div>
          ) : (
            <div className="flex gap-2 overflow-x-auto min-w-0 flex-1">
              <button
                onClick={() => setActiveTab('dashboard')}
                className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                  activeTab === 'dashboard'
                    ? 'border-zu-primary text-zu-primary'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <ShieldCheck className="w-4 h-4" />
                <span>{isRtl ? 'لوحة تحكم مدير الجودة' : 'Quality Manager Dashboard'}</span>
              </button>

              <button
                onClick={() => setActiveTab('audits')}
                className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                  activeTab === 'audits'
                    ? 'border-zu-primary text-zu-primary'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <ClipboardList className="w-4 h-4" />
                <span>{isRtl ? 'عمليات التدقيق' : 'Audits'}</span>
                <span className="text-[11px] bg-blue-100 text-blue-700 font-bold px-1.5 py-0.5 rounded-full">
                  {audits.length}
                </span>
              </button>

              {isQualityManager && (
                <button
                  data-testid="nav-submissions-tab"
                  onClick={() => setActiveTab('submissions')}
                  className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                    activeTab === 'submissions'
                      ? 'border-zu-primary text-zu-primary'
                      : 'border-transparent text-zu-text-muted hover:text-zu-text'
                  }`}
                >
                  <Inbox className="w-4 h-4" />
                  <span>{isRtl ? 'تسليمات المركز الصحي' : 'HC Submissions'}</span>
                  {metrics?.submissions && metrics.submissions.incomingSubmittedForReview > 0 && (
                    <span className="text-[11px] bg-indigo-100 text-indigo-800 font-bold px-1.5 py-0.5 rounded-full">
                      {metrics.submissions.incomingSubmittedForReview}
                    </span>
                  )}
                </button>
              )}

            <button
              onClick={() => setActiveTab('standards')}
              className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                activeTab === 'standards'
                  ? 'border-zu-primary text-zu-primary'
                  : 'border-transparent text-zu-text-muted hover:text-zu-text'
              }`}
            >
              <BookOpen className="w-4 h-4" />
              <span>{isRtl ? 'المعايير القياسية' : 'Standards Catalog'}</span>
              <span className="text-[11px] bg-slate-100 text-slate-700 font-bold px-1.5 py-0.5 rounded-full">
                {standards.length}
              </span>
            </button>

            <button
              onClick={() => setActiveTab('policies')}
              className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                activeTab === 'policies'
                  ? 'border-zu-primary text-zu-primary'
                  : 'border-transparent text-zu-text-muted hover:text-zu-text'
              }`}
            >
              <FileText className="w-4 h-4" />
              <span>{isRtl ? 'السياسات والإجراءات' : 'Policies & Procedures'}</span>
            </button>

            {isQualityManager && (
              <button
                data-testid="nav-submission-officer-tab"
                onClick={() => setActiveTab('officers')}
                className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                  activeTab === 'officers'
                    ? 'border-zu-primary text-zu-primary'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <UserCheck className="w-4 h-4" />
                <span>{isRtl ? 'المكلّف برفع تقارير المركز الصحي' : 'Health Center Submission Officer'}</span>
              </button>
            )}

            {isQualityManager && (
              <button
                data-testid="nav-quality-officers-tab"
                onClick={() => setActiveTab('quality-officers')}
                className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                  activeTab === 'quality-officers'
                    ? 'border-zu-primary text-zu-primary'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <Users className="w-4 h-4" />
                <span>{isRtl ? 'مسؤولو الجودة والتكليف' : 'Quality Officers'}</span>
              </button>
            )}

            <button
              onClick={() => setActiveTab('units')}
              className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                activeTab === 'units'
                  ? 'border-zu-primary text-zu-primary'
                  : 'border-transparent text-zu-text-muted hover:text-zu-text'
              }`}
            >
              <Building2 className="w-4 h-4" />
              <span>{isRtl ? 'الهيكل المؤسسي' : 'Organizational Units'}</span>
              <span className="text-[11px] bg-slate-100 text-slate-700 font-bold px-1.5 py-0.5 rounded-full">
                {units.length}
              </span>
            </button>

            <button
              data-testid="nav-v2-entities-tab"
              onClick={() => setActiveTab('v2-entities')}
              className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                activeTab === 'v2-entities'
                  ? 'border-zu-primary text-zu-primary'
                  : 'border-transparent text-zu-text-muted hover:text-zu-text'
              }`}
            >
              <ListTree className="w-4 h-4" />
              <span>{isRtl ? 'بوابة كيانات V2' : 'V2 Entities'}</span>
              <span className="text-[11px] bg-indigo-100 text-indigo-800 font-bold px-1.5 py-0.5 rounded-full">
                8
              </span>
            </button>
          </div>
          )}

          <button
            onClick={() => loadData()}
            disabled={loading}
            className="flex items-center gap-1.5 text-xs text-zu-text-muted hover:text-zu-primary transition-colors py-2 shrink-0 ms-3"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            <span>{isRtl ? 'تحديث البيانات' : 'Refresh'}</span>
          </button>
        </div>
      </nav>

      {/* 3. Main Body */}
      <main className="max-w-7xl mx-auto p-6 flex-1 w-full">
        {!isOperationalV1User ? (
          <div className="bg-white rounded-xl border border-amber-200 shadow-xs p-8 max-w-xl mx-auto my-12 text-center" data-testid="non-operational-landing">
            <div className="w-12 h-12 rounded-full bg-amber-100 text-amber-700 flex items-center justify-center mx-auto mb-4">
              <AlertCircle className="w-6 h-6" />
            </div>
            <h2 className="text-base font-bold text-zu-text mb-2">
              {isRtl ? 'الحساب غير مفعّل للعمليات التشغيلية في V1' : 'Account Outside V1 Operational Scope'}
            </h2>
            <p className="text-xs text-zu-text-muted leading-relaxed mb-4">
              {isRtl
                ? 'يقتصر التشغيل المعتمد في الإصدار الأول V1 حصرياً على مدير الجودة والمكلّف برفع تقارير المركز الصحي بموجب متطلبات الحوكمة المؤسسية.'
                : 'V1 operational access is restricted to the Quality Manager and the Health Center Submission Officer per institutional governance rules.'}
            </p>
            <div className="text-[11px] font-mono bg-slate-50 border border-slate-200 text-slate-700 px-3 py-2 rounded-lg inline-block">
              {isRtl ? 'الأدوار المسجلة للحساب: ' : 'Registered Roles: '}
              {currentUser.roles.join(', ')}
            </div>
          </div>
        ) : isPureHealthCenterRep ? (
          hcActiveTab === 'guide' ? (
            <HealthCenterRequirementsGuide
              isRtl={isRtl}
              onNavigateToSubmissions={() => navigateHcTab('submissions')}
              unitCode={currentUser?.assignedUnitCode || undefined}
              unitNameAr={currentUser?.assignedUnitNameAr}
              unitNameEn={currentUser?.assignedUnitNameEn}
            />
          ) : (
            <HealthCenterSubmissionsWorkspace currentUser={currentUser} isRtl={isRtl} />
          )
        ) : (
        <>
        {error && (
          <div className="mb-6 p-4 rounded-lg bg-red-50 border border-red-200 text-red-800 flex items-center gap-3 text-sm">
            <AlertCircle className="w-5 h-5 text-red-600 shrink-0" />
            <div>
              <p className="font-semibold">{isRtl ? 'تعذر استرجاع البيانات من الخادم' : 'Server connection failed'}</p>
              <p className="text-xs text-red-700">{error}</p>
            </div>
          </div>
        )}

        {/* Tab 1: Quality Manager Dashboard */}
        {activeTab === 'dashboard' && (
          <div className="space-y-6">
            {/* KPI Metrics Computed Strictly from PostgreSQL */}
            <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
              <div className="bg-white p-5 rounded-xl border border-zu-border shadow-xs">
                <div className="flex items-center justify-between mb-2">
                  <span className="text-xs font-semibold text-zu-text-muted">
                    {isRtl ? 'عمليات التدقيق الجارية' : 'Active Audits'}
                  </span>
                  <div className="w-8 h-8 rounded-lg bg-blue-50 text-zu-primary flex items-center justify-center">
                    <FileText className="w-4 h-4" />
                  </div>
                </div>
                <div className="text-2xl font-bold text-zu-text">
                  {metrics ? metrics.activeAudits : (loading ? '—' : 0)}
                </div>
                <p className="text-[11px] text-zu-text-muted mt-1 flex items-center gap-1">
                  <span className="w-1.5 h-1.5 rounded-full bg-blue-500" />
                  {isRtl ? 'محسوبة من سجلات النظام الفعلية' : 'Calculated from actual DB records'}
                </p>
              </div>

              <div className="bg-white p-5 rounded-xl border border-zu-border shadow-xs">
                <div className="flex items-center justify-between mb-2">
                  <span className="text-xs font-semibold text-zu-text-muted">
                    {isRtl ? 'الأدلة المفحوصة والمجتازة' : 'Verified Evidence'}
                  </span>
                  <div className="w-8 h-8 rounded-lg bg-green-50 text-status-success flex items-center justify-center">
                    <CheckCircle2 className="w-4 h-4" />
                  </div>
                </div>
                <div className="text-2xl font-bold text-zu-text">
                  {metrics ? metrics.verifiedEvidence : (loading ? '—' : 0)}
                </div>
                <p className="text-[11px] text-zu-text-muted mt-1 flex items-center gap-1">
                  <span className="w-1.5 h-1.5 rounded-full bg-green-500" />
                  {isRtl ? 'طبقة مفحوصة تقنياً (قيد التجميد المؤسسي)' : 'Technical validation (Frozen)'}
                </p>
              </div>

              <div className="bg-white p-5 rounded-xl border border-zu-border shadow-xs">
                <div className="flex items-center justify-between mb-2">
                  <span className="text-xs font-semibold text-zu-text-muted">
                    {isRtl ? 'حالات عدم المطابقة المفتوحة' : 'Open CARs'}
                  </span>
                  <div className="w-8 h-8 rounded-lg bg-amber-50 text-status-warning flex items-center justify-center">
                    <AlertCircle className="w-4 h-4" />
                  </div>
                </div>
                <div className="text-2xl font-bold text-zu-text">
                  {metrics ? metrics.openCars : (loading ? '—' : 0)}
                </div>
                <p className="text-[11px] text-zu-text-muted mt-1 flex items-center gap-1">
                  <span className="w-1.5 h-1.5 rounded-full bg-amber-500" />
                  {isRtl ? 'بانتظار إجراءات تصحيحية معتمدة' : 'Awaiting corrective action'}
                </p>
              </div>

              <div className="bg-white p-5 rounded-xl border border-zu-border shadow-xs">
                <div className="flex items-center justify-between mb-2">
                  <span className="text-xs font-semibold text-zu-text-muted">
                    {isRtl ? 'إجراءات مستعجلة للمراجعة' : 'Urgent Actions'}
                  </span>
                  <div className="w-8 h-8 rounded-lg bg-red-50 text-status-danger flex items-center justify-center">
                    <Clock className="w-4 h-4" />
                  </div>
                </div>
                <div className="text-2xl font-bold text-zu-text">
                  {metrics ? metrics.urgentActions : (loading ? '—' : 0)}
                </div>
                <p className="text-[11px] text-zu-text-muted mt-1 flex items-center gap-1">
                  <span className="w-1.5 h-1.5 rounded-full bg-red-500" />
                  {isRtl ? 'تقارير بانتظار قرار مدير الجودة' : 'Awaiting Quality Manager action'}
                </p>
              </div>
            </div>

            {/* Audit Lifecycle Statuses Distribution Bar (Deep Synchronization) */}
            {metrics && (
              <div className="bg-white rounded-xl border border-zu-border shadow-xs p-5">
                <div className="flex items-center justify-between mb-3">
                  <div>
                    <h3 className="text-xs font-bold text-zu-text">
                      {isRtl ? 'توزيع العمليات حسب مراحل دورة التدقيق الداخلي' : 'Audit Lifecycle Status Distribution'}
                    </h3>
                    <p className="text-[11px] text-zu-text-muted">
                      {isRtl ? 'انقر على أي مرحلة للانتقال المباشر وتصفية العمليات في جدول التدقيق' : 'Click any status to drill down and filter the audits list'}
                    </p>
                  </div>
                  <span className="text-[11px] font-semibold text-zu-primary bg-blue-50 px-2 py-0.5 rounded border border-blue-100">
                    {isRtl ? 'مسترجع حياً من PostgreSQL' : 'Live from PostgreSQL'}
                  </span>
                </div>

                <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-9 gap-2">
                  {[
                    { key: 'Draft', labelAr: 'مسودة', labelEn: 'Draft', count: metrics.auditsByStatus.draft, color: 'text-slate-700 bg-slate-50 border-slate-200 hover:border-slate-400' },
                    { key: 'Ready', labelAr: 'جاهز للبدء', labelEn: 'Ready', count: metrics.auditsByStatus.ready, color: 'text-blue-700 bg-blue-50 border-blue-200 hover:border-blue-400' },
                    { key: 'EvidenceCollection', labelAr: 'جمع الأدلة', labelEn: 'Evidence', count: metrics.auditsByStatus.evidenceCollection, color: 'text-amber-700 bg-amber-50 border-amber-200 hover:border-amber-400' },
                    { key: 'Assessment', labelAr: 'التقييم', labelEn: 'Assessment', count: metrics.auditsByStatus.assessment, color: 'text-indigo-700 bg-indigo-50 border-indigo-200 hover:border-indigo-400' },
                    { key: 'QualityReview', labelAr: 'مراجعة الجودة', labelEn: 'Review', count: metrics.auditsByStatus.qualityReview, color: 'text-purple-700 bg-purple-50 border-purple-200 hover:border-purple-400' },
                    { key: 'CorrectiveActions', labelAr: 'إجراءات تصحيحية', labelEn: 'CAP Actions', count: metrics.auditsByStatus.correctiveActions ?? 0, color: 'text-rose-700 bg-rose-50 border-rose-200 hover:border-rose-400' },
                    { key: 'CapPlanRequired', labelAr: 'خطة تصحيح', labelEn: 'CAP Plan', count: metrics.auditsByStatus.capPlanRequired, color: 'text-orange-700 bg-orange-50 border-orange-200 hover:border-orange-400' },
                    { key: 'ReadyForClosure', labelAr: 'جاهز للإغلاق', labelEn: 'Closure', count: metrics.auditsByStatus.readyForClosure, color: 'text-teal-700 bg-teal-50 border-teal-200 hover:border-teal-400' },
                    { key: 'Closed', labelAr: 'مغلق ومعتمد', labelEn: 'Closed', count: metrics.auditsByStatus.closed, color: 'text-green-700 bg-green-50 border-green-200 hover:border-green-400' }
                  ].map(s => (
                    <button
                      key={s.key}
                      onClick={() => handleDrilldownFromDashboard(s.key)}
                      className={`p-2.5 rounded-lg border text-center transition-all ${s.color} flex flex-col justify-between`}
                      title={isRtl ? `تصفية العمليات حسب حالة: ${s.labelAr}` : `Filter by: ${s.labelEn}`}
                    >
                      <span className="text-[10px] font-bold block truncate">
                        {isRtl ? s.labelAr : s.labelEn}
                      </span>
                      <span className="text-lg font-bold block mt-1">
                        {s.count}
                      </span>
                    </button>
                  ))}
                </div>

                {/* V1 Health Center Pilot Summary Strip */}
                <div className="mt-4 pt-3 border-t border-zu-border/70 flex flex-wrap items-center justify-between gap-3 text-xs">
                  <div className="flex items-center gap-2">
                    <span className="px-2 py-0.5 rounded-full bg-emerald-100 text-emerald-800 border border-emerald-200 font-bold text-[10px]">
                      {isRtl ? 'الوحدة التجريبية المفعّلة V1' : 'V1 Active Pilot'}
                    </span>
                    <span className="font-semibold text-zu-text">
                      {isRtl ? 'المركز الصحي (HEALTH_CENTER)' : 'Health Center (HEALTH_CENTER)'}
                    </span>
                  </div>
                  <div className="flex flex-wrap items-center gap-4 text-[11px] text-zu-text-muted">
                    <span>
                      {isRtl ? 'تدقيقات المركز الصحي:' : 'Health Center Audits:'}{' '}
                      <strong className="text-zu-text">{audits.filter(a => a.organizationalUnitCode === 'HEALTH_CENTER').length}</strong>
                    </span>
                    <span>
                      {isRtl ? 'عمليات مغلقة ومعتمدة:' : 'Completed Audits:'}{' '}
                      <strong className="text-emerald-700">{metrics.completedAudits}</strong>
                    </span>
                    <span>
                      {isRtl ? 'نسبة الامتثال المؤسسي:' : 'Compliance Rate:'}{' '}
                      <strong className="text-zu-primary">{metrics.institutionalComplianceRate}%</strong>
                    </span>
                  </div>
                </div>
              </div>
            )}

            {/* Split Section */}
            {isQualityManager && metrics?.submissions && (
              <div className="bg-white rounded-xl border border-zu-border shadow-xs p-5 flex flex-wrap items-center justify-between gap-4">
                <div>
                  <h3 className="text-xs font-bold text-zu-text">
                    {isRtl ? 'ملخص تسليمات المركز الصحي (HEALTH_CENTER)' : 'Health Center Submissions Summary'}
                  </h3>
                  <div className="flex flex-wrap items-center gap-3 mt-2 text-xs">
                    <span className="px-2.5 py-1 rounded-lg bg-indigo-50 text-indigo-800 border border-indigo-200 font-semibold">
                      {isRtl ? 'واردة للمراجعة:' : 'Incoming:'} {metrics.submissions.incomingSubmittedForReview}
                    </span>
                    <span className="px-2.5 py-1 rounded-lg bg-amber-50 text-amber-800 border border-amber-200 font-semibold">
                      {isRtl ? 'قيد المراجعة:' : 'Under Review:'} {metrics.submissions.underReview}
                    </span>
                    <span className="px-2.5 py-1 rounded-lg bg-rose-50 text-rose-800 border border-rose-200 font-semibold">
                      {isRtl ? 'معادة للتصحيح:' : 'Returned:'} {metrics.submissions.returnedForCorrection}
                    </span>
                    <span className="px-2.5 py-1 rounded-lg bg-emerald-50 text-emerald-800 border border-emerald-200 font-semibold">
                      {isRtl ? 'معتمدة:' : 'Accepted:'} {metrics.submissions.acceptedForAuditReview}
                    </span>
                  </div>
                </div>
                <button
                  type="button"
                  onClick={() => setActiveTab('submissions')}
                  className="px-3.5 py-2 rounded-lg bg-sky-700 hover:bg-sky-800 text-white text-xs font-bold"
                >
                  {isRtl ? 'فتح بوابة تسليمات المركز' : 'Open HC Submissions'}
                </button>
              </div>
            )}

            {/* Split Section */}
            <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
              <div className="lg:col-span-2 bg-white rounded-xl border border-zu-border shadow-xs p-6">
                <div className="flex items-center justify-between mb-4">
                  <div>
                    <h2 className="text-base font-bold text-zu-text">
                      {isRtl ? 'سجل عمليات التدقيق المؤسسي' : 'Institutional Audit Records'}
                    </h2>
                    <p className="text-xs text-zu-text-muted">
                      {isRtl ? 'العمليات المعتمدة والمجدولة في دورات التدقيق' : 'Active and scheduled audits across cycles'}
                    </p>
                  </div>
                  {isQualityManager && (
                    <button 
                      onClick={() => openScheduleModal()}
                      className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-zu-primary text-white text-xs font-medium hover:bg-zu-primary-dark transition-colors shadow-xs"
                    >
                      <Plus className="w-3.5 h-3.5" />
                      <span>{isRtl ? 'جدولة تدقيق إداري جديد' : 'Schedule Audit'}</span>
                    </button>
                  )}
                </div>

                {metrics && metrics.recentAudits.length === 0 ? (
                  <div className="text-center py-12 px-4 border border-dashed border-zu-border rounded-lg bg-zu-subtle/50">
                    <div className="w-12 h-12 rounded-full bg-blue-50 text-zu-primary flex items-center justify-center mx-auto mb-3">
                      <FileText className="w-6 h-6" />
                    </div>
                    <h3 className="text-sm font-bold text-zu-text mb-1">
                      {isRtl ? 'لا توجد عمليات تدقيق جارية حاليًا' : 'No active audits currently'}
                    </h3>
                    <p className="text-xs text-zu-text-muted max-w-md mx-auto mb-4">
                      {isRtl 
                        ? 'قاعدة البيانات الفعلية خالية من العمليات المجدولة (لا توجد بيانات وهمية). يمكنك البدء بجدولة أول عملية تدقيق إداري لوحدات الجامعة.'
                        : 'Database contains zero operational records (no mock data). Start by scheduling the first administrative audit.'}
                    </p>
                    {isQualityManager && (
                      <button
                        onClick={() => openScheduleModal()}
                        className="inline-flex items-center gap-1.5 px-4 py-2 rounded-lg bg-zu-primary text-white text-xs font-semibold hover:bg-zu-primary-dark transition-colors shadow-xs"
                      >
                        <Plus className="w-3.5 h-3.5" />
                        <span>{isRtl ? 'جدولة أول تدقيق الآن' : 'Schedule First Audit Now'}</span>
                      </button>
                    )}
                  </div>
                ) : (
                  <div className="overflow-x-auto">
                    <table className="w-full text-xs text-right border-collapse">
                      <thead>
                        <tr className="bg-zu-subtle border-b border-zu-border text-zu-text-muted">
                          <th className="p-3 font-semibold">{isRtl ? 'الوحدة التنظيمية' : 'Unit'}</th>
                          <th className="p-3 font-semibold">{isRtl ? 'المعيار' : 'Standard'}</th>
                          <th className="p-3 font-semibold">{isRtl ? 'الحالة' : 'Status'}</th>
                          <th className="p-3 font-semibold">{isRtl ? 'المدقق الرئيس' : 'Lead Auditor'}</th>
                          <th className="p-3 font-semibold">{isRtl ? 'الفترة' : 'Dates'}</th>
                          <th className="p-3 font-semibold text-center">{isRtl ? 'الإجراء' : 'Action'}</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-zu-border">
                        {metrics?.recentAudits.map(a => {
                          const badge = getStatusBadge(a.currentStatus);
                          return (
                            <tr key={a.id} className="hover:bg-zu-subtle/40 transition-colors">
                              <td className="p-3 font-medium text-zu-text">
                                {isRtl ? a.organizationalUnitNameAr : a.organizationalUnitNameEn}
                                <span className="block font-mono text-[10px] text-zu-text-muted" dir="ltr">{a.organizationalUnitCode}</span>
                              </td>
                              <td className="p-3 font-mono text-[11px] font-semibold text-zu-primary" dir="ltr">
                                {a.standardCode}
                              </td>
                              <td className="p-3">
                                <span className={`px-2 py-0.5 rounded-full text-[10px] font-semibold border ${badge.bg}`}>
                                  {badge.label}
                                </span>
                                <span className="block text-[10px] text-zu-text-muted mt-0.5">
                                  {isRtl
                                    ? `${a.evidenceCount} أدلة • ${a.openFindingsCount} ملاحظات`
                                    : `${a.evidenceCount} evidence • ${a.openFindingsCount} open findings`}
                                </span>
                              </td>
                              <td className="p-3 text-zu-text-muted">
                                {a.leadAuditorNameAr || (isRtl ? 'غير محدد' : 'Unassigned')}
                              </td>
                              <td className="p-3 text-zu-text-muted font-mono text-[10px]" dir="ltr">
                                {a.startDate} → {a.endDate}
                              </td>
                              <td className="p-3 text-center">
                                <button
                                  onClick={() => openAuditFullDetails(a.id)}
                                  disabled={Boolean(loadingAuditId)}
                                  className="px-2 py-1 rounded border border-zu-border bg-white hover:bg-zu-subtle text-zu-text text-[11px] font-medium disabled:opacity-50 disabled:cursor-not-allowed"
                                >
                                  {loadingAuditId === a.id ? (isRtl ? 'جاري التحميل...' : 'Loading...') : (isRtl ? 'عرض التفاصيل' : 'Details')}
                                </button>
                              </td>
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                  </div>
                )}
              </div>

              <div className="bg-white rounded-xl border border-zu-border shadow-xs p-6 flex flex-col">
                <div className="flex items-center justify-between mb-4">
                  <h2 className="text-base font-bold text-zu-text">
                    {isRtl ? 'إجراءات مدير الجودة العاجلة' : 'Quality Manager Urgent Actions'}
                  </h2>
                  <span className="text-xs bg-red-100 text-red-800 font-bold px-2 py-0.5 rounded-full">
                    {metrics ? metrics.urgentActions : 0}
                  </span>
                </div>

                {metrics && metrics.urgentActionItems.length === 0 ? (
                  <div className="flex-1 flex flex-col items-center justify-center py-8 text-center border border-dashed border-zu-border rounded-lg bg-zu-subtle/50 px-4">
                    <CheckCircle2 className="w-10 h-10 text-status-success mb-2" />
                    <h3 className="text-xs font-bold text-zu-text mb-1">
                      {isRtl ? 'لا توجد مهام مستعجلة معلقة' : 'No pending urgent actions'}
                    </h3>
                    <p className="text-[11px] text-zu-text-muted">
                      {isRtl ? 'لا توجد تقارير تدقيق بانتظار الاعتماد أو ملاحظات متأخرة.' : 'No audit reports awaiting approval or overdue findings.'}
                    </p>
                  </div>
                ) : (
                  <div className="space-y-3">
                    {metrics?.urgentActionItems.map((item, idx) => (
                      <div key={`${item.auditId}-${item.actionType}-${idx}`} className="p-3 rounded-lg border border-red-200 bg-red-50/50 text-xs">
                        <div className="flex items-center justify-between mb-1">
                          <span className="font-bold text-red-900">{item.unitNameAr}</span>
                          <span className="text-[10px] font-semibold text-red-700 bg-red-100 px-1.5 py-0.5 rounded">
                            {item.severity}
                          </span>
                        </div>
                        <p className="text-zu-text-muted mb-2">{item.descriptionAr}</p>
                        <div className="flex items-center justify-between text-[10px] text-red-700">
                          <span>{isRtl ? 'تاريخ الاستحقاق: ' : 'Due: '}{item.dueDate}</span>
                          <button 
                            type="button"
                            data-testid={`urgent-review-btn-${item.auditId}`}
                            disabled={!item.auditId || Boolean(loadingAuditId)}
                            onClick={() => handleUrgentReview(item)}
                            className="font-bold underline hover:text-red-900 disabled:opacity-50 disabled:cursor-not-allowed"
                          >
                            {loadingAuditId === item.auditId
                              ? (isRtl ? 'جاري التحميل...' : 'Loading...')
                              : (isRtl ? 'مراجعة الآن' : 'Review')}
                          </button>
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            </div>
          </div>
        )}

        {/* Tab 2: Full Audits Tab with Multi-Unit & Multi-Criteria Filtering */}
        {activeTab === 'audits' && (
          <QualityManagerAuditList
            audits={audits}
            loading={loadingAudits}
            units={units}
            standards={standards}
            filterUnitId={filterUnitId}
            filterStandardId={filterStandardId}
            filterStatus={filterStatus}
            hasActiveFilters={hasActiveFilters}
            onUnitFilterChange={handleUnitFilterChange}
            onStandardFilterChange={handleStandardFilterChange}
            onStatusFilterChange={handleStatusFilterChange}
            onResetFilters={handleResetFilters}
            onOpenScheduleModal={() => openScheduleModal()}
            onOpenDetails={openAuditFullDetails}
            loadingAuditId={loadingAuditId}
            onOpenAuditDetails={openAuditDetails}
            onPromoteAudit={setAuditToPromote}
            onStartEvidenceCollection={setAuditToStartEvidence}
            onOpenScope={setAuditForScope}
            onOpenChecklist={setAuditForChecklist}
            onOpenFindings={setAuditForFindings}
            onOpenEvidenceWorkspace={setActiveAuditForEvidence}
            onV1Transition={setAuditToTransition}
            onOpenAiReview={setAuditForAiReview}
            onOpenReport={setAuditForReport}
            isQualityManager={isQualityManager}
            getStatusBadge={getStatusBadge}
            isRtl={isRtl}
          />
        )}

        {/* Tab 2S: Health Center Submissions & QM Review */}
        {activeTab === 'submissions' && isQualityManager && (
          <QmIncomingSubmissionsView
            isRtl={isRtl}
            onSubmissionsChanged={() => loadData()}
          />
        )}

        {/* Tab 2A: ISO Standards Catalog & Ratification */}
        {activeTab === 'standards' && (
          <StandardsCatalogView
            standards={standards}
            isRtl={isRtl}
            isQualityManager={isQualityManager}
            onRefreshStandards={() => loadData()}
          />
        )}

        {/* Tab 2B: Policies & Procedures Management (Versioned Quality Policies Registry) */}
        {activeTab === 'policies' && (
          <PolicyManagerView
            isQualityManager={isQualityManager}
            isRtl={isRtl}
            audits={audits}
            standards={standards}
          />
        )}

        {/* Tab 3: Health Center Submission Officer Governance */}
        {activeTab === 'officers' && isQualityManager && (
          <div className="space-y-6">
            <HealthCenterRepSection isRtl={isRtl} />
          </div>
        )}

        {/* Tab 3B: Quality Officers Lifecycle Governance (QM Exclusive) */}
        {activeTab === 'quality-officers' && isQualityManager && (
          <div className="space-y-6">
            <QualityOfficerSection isRtl={isRtl} onChanged={() => loadData()} />
          </div>
        )}

        {/* Tab 3C: V2 Multi-Entity Experiences & Catalogue Governance */}
        {activeTab === 'v2-entities' && (
          <V2EntityWorkspace
            lang={lang}
            isQualityManager={isQualityManager}
            units={units}
            audits={audits}
            onScheduleForUnit={(unitId) => openScheduleModal(unitId)}
            onPromoteAudit={setAuditToPromote}
            onStartEvidenceCollection={setAuditToStartEvidence}
            onOpenScope={setAuditForScope}
            onOpenChecklist={setAuditForChecklist}
            onOpenEvidenceWorkspace={setActiveAuditForEvidence}
            onOpenFindings={setAuditForFindings}
            onV1Transition={setAuditToTransition}
            onOpenAiReview={setAuditForAiReview}
            onOpenReport={setAuditForReport}
          />
        )}

        {/* Tab 4: Organizational Units Overview (Hierarchical Tree + Flat Table) */}
        {activeTab === 'units' && (
          <div className="bg-white rounded-xl border border-zu-border shadow-xs p-6">
            <div className="flex flex-wrap items-center justify-between gap-3 mb-6">
              <div>
                <h2 className="text-base font-bold text-zu-text">
                  {isRtl ? 'الهيكل المؤسسي المعتمد لجامعة الزرقاء' : 'Zarqa University Approved Organizational Units'}
                </h2>
                <p className="text-xs text-zu-text-muted">
                  {isRtl ? 'التدرج الهرمي للوحدات التنظيمية في جامعة الزرقاء ومسؤولو الجودة المعيّنون ونطاق V1' : 'Hierarchical organizational chart, assigned Quality Officers, and V1 operational scope'}
                </p>
              </div>
              <div className="flex items-center gap-2">
                <div className="inline-flex rounded-lg border border-zu-border bg-zu-subtle p-0.5 text-xs">
                  <button
                    type="button"
                    onClick={() => setUnitsViewMode('tree')}
                    className={`px-2.5 py-1 rounded-md font-semibold flex items-center gap-1 transition-colors ${
                      unitsViewMode === 'tree' ? 'bg-white text-zu-primary shadow-xs' : 'text-zu-text-muted hover:text-zu-text'
                    }`}
                  >
                    <ListTree className="w-3.5 h-3.5" />
                    <span>{isRtl ? 'عرض شجري' : 'Hierarchy Tree'}</span>
                  </button>
                  <button
                    type="button"
                    onClick={() => setUnitsViewMode('table')}
                    className={`px-2.5 py-1 rounded-md font-semibold flex items-center gap-1 transition-colors ${
                      unitsViewMode === 'table' ? 'bg-white text-zu-primary shadow-xs' : 'text-zu-text-muted hover:text-zu-text'
                    }`}
                  >
                    <LayoutList className="w-3.5 h-3.5" />
                    <span>{isRtl ? 'جدول مسطح' : 'Flat Table'}</span>
                  </button>
                </div>
                <div className="text-xs font-semibold px-3 py-1 bg-zu-subtle text-zu-primary rounded-md border border-zu-border">
                  {units.length} {isRtl ? 'وحدات معتمدة' : 'Approved Units'}
                </div>
              </div>
            </div>

            {unitsViewMode === 'tree' ? (
              <div className="space-y-2">
                {(() => {
                  const unitIds = new Set(units.map(u => u.id));
                  const childrenMap = new Map<string | null, OrganizationalUnit[]>();
                  for (const u of units) {
                    const parentKey = u.parentUnitId && unitIds.has(u.parentUnitId) ? u.parentUnitId : null;
                    const list = childrenMap.get(parentKey) ?? [];
                    list.push(u);
                    childrenMap.set(parentKey, list);
                  }
                  const renderNode = (unit: OrganizationalUnit, depth: number): React.ReactNode => {
                    const children = childrenMap.get(unit.id) ?? [];
                    const isPilot = unit.code === 'HEALTH_CENTER';
                    return (
                      <div key={unit.id} className={depth > 0 ? 'ms-6 ps-4 border-s-2 border-zu-border/70 mt-2' : ''}>
                        <div
                          className={`p-3 rounded-lg border flex flex-wrap items-center justify-between gap-2 ${
                            isPilot
                              ? 'bg-emerald-50/70 border-emerald-300'
                              : 'bg-zu-subtle/30 border-zu-border hover:bg-zu-subtle/60'
                          }`}
                        >
                          <div className="flex items-center gap-2.5 flex-wrap">
                            <Building2 className={`w-4 h-4 ${isPilot ? 'text-emerald-700' : 'text-zu-primary'}`} />
                            <span className="font-bold text-xs text-zu-text">
                              {isRtl ? unit.nameAr : unit.nameEn || unit.nameAr}
                            </span>
                            <span className="font-mono text-[10px] px-1.5 py-0.5 rounded bg-white border border-zu-border text-zu-primary font-semibold" dir="ltr">
                              {unit.code}
                            </span>
                            <span className="px-2 py-0.5 rounded text-[10px] font-semibold bg-slate-100 text-slate-700">
                              {unit.unitType}
                            </span>
                            {isPilot ? (
                              <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-emerald-100 text-emerald-800 border border-emerald-300">
                                {isRtl ? '★ الوحدة التجريبية المفعّلة V1' : '★ V1 Active Pilot'}
                              </span>
                            ) : isOperationalEntityUnit(unit.code, unit.unitType) ? (
                              <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-indigo-100 text-indigo-800 border border-indigo-300">
                                {isRtl ? '★ وحدة تشغيلية مفعّلة V2' : '★ V2 Operational'}
                              </span>
                            ) : (
                              <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-slate-100 text-slate-600 border border-slate-200">
                                {isRtl ? 'عرض هيكلي / قراءة فقط' : 'Read-Only'}
                              </span>
                            )}
                          </div>
                          <div className="text-[11px] flex items-center gap-3">
                            {children.length > 0 && (
                              <span className="text-zu-text-muted">
                                {children.length} {isRtl ? 'وحدات فرعية' : 'sub-units'}
                              </span>
                            )}
                          </div>
                        </div>
                        {children.map(child => renderNode(child, depth + 1))}
                      </div>
                    );
                  };
                  const roots = childrenMap.get(null) ?? [];
                  return roots.length > 0 ? roots.map(r => renderNode(r, 0)) : (
                    <div className="text-center py-8 text-xs text-zu-text-muted">
                      {isRtl ? 'لا توجد وحدات تنظيمية مسجلة' : 'No organizational units found'}
                    </div>
                  );
                })()}
              </div>
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full text-xs text-right border-collapse">
                  <thead>
                    <tr className="bg-zu-subtle border-b border-zu-border text-zu-text-muted">
                      <th className="p-3 font-semibold">{isRtl ? 'رمز الوحدة' : 'Code'}</th>
                      <th className="p-3 font-semibold">{isRtl ? 'الاسم الرسمي (عربي)' : 'Arabic Name'}</th>
                      <th className="p-3 font-semibold">{isRtl ? 'الاسم الرسمي (إنجليزي)' : 'English Name'}</th>
                      <th className="p-3 font-semibold">{isRtl ? 'التصنيف المؤسسي' : 'Type'}</th>
                      <th className="p-3 font-semibold">{isRtl ? 'نطاق V1' : 'V1 Scope'}</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-zu-border">
                    {units.map(u => (
                      <tr key={u.id} className="hover:bg-zu-subtle/40 transition-colors">
                        <td className="p-3 font-mono text-[11px] font-semibold text-zu-primary">
                          <span dir="ltr">{u.code}</span>
                        </td>
                        <td className="p-3 font-medium text-zu-text">{u.nameAr}</td>
                        <td className="p-3 text-zu-text-muted" dir="ltr">{u.nameEn}</td>
                        <td className="p-3">
                          <span className="px-2 py-0.5 rounded text-[10px] font-semibold bg-slate-100 text-slate-700">
                            {u.unitType}
                          </span>
                        </td>
                        <td className="p-3">
                          {u.code === 'HEALTH_CENTER' ? (
                            <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-emerald-100 text-emerald-800 border border-emerald-200">
                              {isRtl ? 'مفعّلة V1' : 'V1 Pilot'}
                            </span>
                          ) : (
                            <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-slate-100 text-slate-600">
                              {isRtl ? 'قراءة فقط' : 'Read-Only'}
                            </span>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        )}
        </>
        )}
      </main>

      {/* 4. Modal: Audit Scheduling Dialog */}
      <ScheduleAuditModal
        isOpen={schedulingModalOpen}
        onClose={() => setSchedulingModalOpen(false)}
        onSubmit={handleScheduleSubmit}
        units={units}
        standards={standards}
        candidates={candidates}
        auditCycles={auditCycles}
        schedUnitId={schedUnitId}
        setSchedUnitId={setSchedUnitId}
        schedStandardId={schedStandardId}
        setSchedStandardId={setSchedStandardId}
        schedCycleId={schedCycleId}
        setSchedCycleId={setSchedCycleId}
        schedStartDate={schedStartDate}
        setSchedStartDate={setSchedStartDate}
        schedEndDate={schedEndDate}
        setSchedEndDate={setSchedEndDate}
        schedAuditorId={schedAuditorId}
        setSchedAuditorId={setSchedAuditorId}
        schedScope={schedScope}
        setSchedScope={setSchedScope}
        schedError={schedError}
        schedSubmitting={schedSubmitting}
        isRtl={isRtl}
      />

      {/* 5. Modal: Audit Details & Transition History */}
      {selectedAuditDetail && (
        <div className="fixed inset-0 z-50 bg-slate-900/40 backdrop-blur-xs flex items-center justify-center p-4">
          <div className="bg-white rounded-xl shadow-xl border border-zu-border w-full max-w-2xl overflow-hidden animate-in fade-in zoom-in-95 duration-150 flex flex-col max-h-[85vh]">
            <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex items-center justify-between">
              <div>
                <h3 className="text-sm font-bold text-zu-text">
                  {isRtl ? 'تفاصيل عملية التدقيق وسجل الانتقالات' : 'Audit Details & Workflow Transitions'}
                </h3>
                <p className="text-xs text-zu-text-muted">
                  {selectedAuditDetail.organizationalUnitNameAr} — {selectedAuditDetail.standardCode}
                </p>
              </div>

              <button 
                onClick={() => setSelectedAuditDetail(null)}
                className="text-zu-text-muted hover:text-zu-text p-1 rounded-md"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            <div className="p-6 overflow-y-auto flex-1 space-y-5 text-xs">
              {/* Audit Summary Grid */}
              <div className="grid grid-cols-2 sm:grid-cols-3 gap-3 p-3.5 bg-zu-subtle rounded-xl border border-zu-border">
                <div>
                  <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'الوحدة التنظيمية:' : 'Unit:'}</span>
                  <span className="font-bold text-zu-text">{selectedAuditDetail.organizationalUnitNameAr}</span>
                </div>
                <div>
                  <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'المعيار المرجعي:' : 'Standard:'}</span>
                  <span className="font-bold text-zu-primary font-mono" dir="ltr">{selectedAuditDetail.standardCode}</span>
                </div>
                <div>
                  <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'الحالة الحالية:' : 'Status:'}</span>
                  <span className={`inline-block px-2 py-0.5 rounded-full text-[10px] font-semibold border ${getStatusBadge(selectedAuditDetail.currentStatus).bg}`}>
                    {getStatusBadge(selectedAuditDetail.currentStatus).label}
                  </span>
                </div>
                <div>
                  <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'المدقق الرئيس:' : 'Lead Auditor:'}</span>
                  <span className="font-bold text-zu-text">{selectedAuditDetail.leadAuditorNameAr || '—'}</span>
                </div>
                <div>
                  <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'الفترة المجدولة:' : 'Dates:'}</span>
                  <span className="font-mono text-[11px] text-zu-text" dir="ltr">
                    {selectedAuditDetail.startDate} → {selectedAuditDetail.endDate}
                  </span>
                </div>
                <div>
                  <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'تاريخ الإنشاء:' : 'Created:'}</span>
                  <span className="text-zu-text">
                    {new Date(selectedAuditDetail.createdAtUtc).toLocaleDateString(isRtl ? 'ar-JO' : 'en-US')}
                  </span>
                </div>
              </div>

              {/* Transitions History Section — Interactive Visual Timeline */}
              <QualityManagerAuditTimeline
                transitions={selectedAuditDetail.transitions}
                getStatusBadge={getStatusBadge}
                isRtl={isRtl}
              />
            </div>

            <div className="p-4 border-t border-zu-border bg-zu-subtle/40 flex justify-end">
              <button
                onClick={() => setSelectedAuditDetail(null)}
                className="px-4 py-1.5 rounded-lg bg-white border border-zu-border text-xs font-medium text-zu-text hover:bg-zu-subtle transition-colors"
              >
                {isRtl ? 'إغلاق' : 'Close'}
              </button>
            </div>
          </div>
        </div>
      )}

      {/* 5.1. Modal: Quality Manager Comprehensive Audit Details */}
      <QualityManagerAuditDetails
        audit={activeDetailsAudit}
        isOpen={!!activeDetailsAudit}
        onClose={() => setActiveDetailsAudit(null)}
        onOpenEvidenceWorkspace={setActiveAuditForEvidence}
        onOpenWorkflowTransition={a => {
          setActiveDetailsAudit(null);
          setAuditToTransition(a);
        }}
        isQualityManager={isQualityManager}
        getStatusBadge={getStatusBadge}
        isRtl={isRtl}
      />

      {/* 5.2. Modal: Quality Manager Audit Promotion (T-01: Draft -> Ready) */}
      <PromoteAuditModal
        isOpen={!!auditToPromote}
        onClose={() => setAuditToPromote(null)}
        audit={auditToPromote}
        onSuccess={handlePromoteSuccess}
        candidates={candidates}
        onAuditUpdated={handlePromoteSuccess}
        isRtl={isRtl}
      />

      {/* 5.2.0. Modal: Audit Scope & Applicability Snapshot */}
      <AuditScopeModal
        isOpen={!!auditForScope}
        onClose={() => setAuditForScope(null)}
        audit={auditForScope}
        isRtl={isRtl}
        isQualityManager={isQualityManager}
        onUpdated={() => loadData()}
      />

      {/* 5.2.0b. Modal: Audit Findings & CAP Event Ledger */}
      <AuditFindingsCapModal
        isOpen={!!auditForFindings}
        onClose={() => setAuditForFindings(null)}
        audit={auditForFindings}
        isRtl={isRtl}
        isQualityManager={isQualityManager}
        candidateUsers={candidates}
        onUpdated={() => loadData()}
      />

      {/* 5.2.1. Modal: Quality Manager Start Evidence Collection (T-02: Ready -> EvidenceCollection) */}
      <StartEvidenceCollectionModal
        isOpen={!!auditToStartEvidence}
        onClose={() => setAuditToStartEvidence(null)}
        audit={auditToStartEvidence}
        onSuccess={handleStartEvidenceCollectionSuccess}
        isRtl={isRtl}
      />

      {/* 5.3. Modal: Evidence Management Workspace (Stage 6.3.1.2) */}
      <EvidenceWorkspaceModal
        isOpen={!!activeAuditForEvidence}
        onClose={() => setActiveAuditForEvidence(null)}
        audit={activeAuditForEvidence}
        currentUser={currentUser}
        getStatusBadge={getStatusBadge}
        isRtl={isRtl}
      />

      {/* 5.4. V1 Audit Lifecycle Transition Modal (T-03, T-04, T-07, T-10) */}
      <AuditTransitionModal
        isOpen={!!auditToTransition}
        onClose={() => setAuditToTransition(null)}
        audit={auditToTransition}
        onSuccess={handleStartEvidenceCollectionSuccess}
        isRtl={isRtl}
      />

      {/* 5.5. Multi-Agent AI Advisory & QM Review Panel */}
      <AiReviewPanelModal
        isOpen={!!auditForAiReview}
        onClose={() => setAuditForAiReview(null)}
        audit={auditForAiReview}
        isRtl={isRtl}
      />

      {/* 5.6. Official Audit Report & Print PDF */}
      <AuditReportModal
        isOpen={!!auditForReport}
        onClose={() => setAuditForReport(null)}
        audit={auditForReport}
        isRtl={isRtl}
        isQualityManager={isQualityManager}
        onUpdated={() => loadData()}
      />

      {/* 5.7. Official University Internal Audit Checklist (13 Domains / 31 Qs / 36 Evidence Items) */}
      <AuditChecklistModal
        isOpen={!!auditForChecklist}
        onClose={() => setAuditForChecklist(null)}
        audit={auditForChecklist}
        isRtl={isRtl}
        isQualityManager={isQualityManager}
        onOpenEvidenceWorkspace={a => {
          setAuditForChecklist(null);
          setActiveAuditForEvidence(a);
        }}
        onUpdated={() => loadData()}
      />

      {/* 7. Footer */}
      <footer className="bg-white border-t border-zu-border py-4 px-6 text-center text-xs text-zu-text-muted mt-auto">
        <p>
          {isRtl 
            ? 'نظام ZU-ISO-System — عمادة التطوير الأكاديمي وضمان الجودة | جامعة الزرقاء © 2026' 
            : 'ZU-ISO-System — Deanship of Academic Development & Quality Assurance | Zarqa University © 2026'}
        </p>
      </footer>
    </div>
  );
}
