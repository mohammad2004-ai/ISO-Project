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
import { UnitRepresentativesSection } from './components/officers/UnitRepresentativesSection';
import { QualityOfficerSection } from './components/officers/QualityOfficerSection';
import { AuditScopeModal } from './components/audits/AuditScopeModal';
import { AuditChecklistModal } from './components/audits/AuditChecklistModal';
import { AuditFindingsCapModal } from './components/audits/AuditFindingsCapModal';
import { QmCommandCenter } from './components/dashboard/QmCommandCenter';
import { SystemConfigurationView } from './components/governance/SystemConfigurationView';
import { V2EntityWorkspace } from './entities/V2EntityWorkspace';
import { isOperationalEntityUnit, type V2EntityCode } from './entities/entityExperiences';
import { resolveEntityWorkspace } from './entities/registry/entityWorkspaceResolver';
import type { EntityWorkspaceSubTab } from './entities/registry/entityWorkspaceTypes';
import { UnmappedEntityWorkspace } from './entities/shared/UnmappedEntityWorkspace';
import { fetchV2EvidenceOverview } from './services/api';
import type { V2CrossEntityEvidenceOverviewDto } from './types/api';
import { 
  Building2, 
  AlertCircle, 
  FileText, 
  ShieldCheck, 
  RefreshCw, 
  Globe, 
  Database, 
  Users,
  X, 
  ClipboardList,
  LogOut,
  BookOpen,
  ListTree,
  LayoutList,
  Inbox,
  Settings2,
  FolderOpen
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
  const [activeTab, setActiveTab] = useState<'dashboard' | 'directory' | 'audits' | 'submissions' | 'policies' | 'governance' | 'system-config'>('dashboard');
  const [directoryView, setDirectoryView] = useState<'workspaces' | 'hierarchy'>('workspaces');
  const [submissionsView, setSubmissionsView] = useState<'incoming' | 'evidence'>('incoming');
  const [policiesView, setPoliciesView] = useState<'policies' | 'standards'>('policies');
  const [governanceView, setGovernanceView] = useState<'all' | 'hc-rep' | 'unit-reps' | 'quality-officers'>('all');
  const [crossEntityEvidence, setCrossEntityEvidence] = useState<V2CrossEntityEvidenceOverviewDto | null>(null);
  const [loadingCrossEvidence, setLoadingCrossEvidence] = useState<boolean>(false);
  const [unitsViewMode, setUnitsViewMode] = useState<'tree' | 'table'>('tree');
  const [repSubTab, setRepSubTab] = useState<EntityWorkspaceSubTab>('submissions');

  const navigateQmTab = (tab: 'audits' | 'submissions' | 'policies' | 'standards' | 'units' | 'v2-entities' | 'directory' | 'governance' | 'system-config') => {
    if (tab === 'v2-entities') {
      setActiveTab('directory');
      setDirectoryView('workspaces');
    } else if (tab === 'units') {
      setActiveTab('directory');
      setDirectoryView('hierarchy');
    } else if (tab === 'standards') {
      setActiveTab('policies');
      setPoliciesView('standards');
    } else if (tab === 'policies') {
      setActiveTab('policies');
      setPoliciesView('policies');
    } else {
      setActiveTab(tab);
    }
  };
  const [selectedWorkspaceEntityCode, setSelectedWorkspaceEntityCode] = useState<V2EntityCode | undefined>(undefined);
  const [selectedWorkspaceUnitId, setSelectedWorkspaceUnitId] = useState<string | undefined>(undefined);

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
  const hasHcRepRole = currentUser?.roles.includes('ROLE_HEALTH_CENTER_REP') ?? false;
  const hasUnitRepRole = currentUser?.roles.includes('ROLE_UNIT_REPRESENTATIVE') ?? false;
  const isPureHealthCenterRep = hasHcRepRole && !isQualityManager;
  const isPureV2UnitRep = hasUnitRepRole && !hasHcRepRole && !isQualityManager;
  const isOperationalV1User = isQualityManager || isPureHealthCenterRep || isPureV2UnitRep;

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
    <div className={`min-h-screen bg-zu-canvas flex flex-col overflow-x-hidden ${isRtl ? 'font-arabic' : 'font-sans'}`}>
      {/* 1. Header with Dev Quality Manager Identity and Live DB Pill */}
      <header className="bg-white border-b border-zu-border px-4 sm:px-6 py-3.5 shadow-sm sticky top-0 z-40">
        <div className="max-w-7xl mx-auto flex flex-wrap items-center justify-between gap-3">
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

          <div className="flex flex-wrap items-center gap-2 sm:gap-4">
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
                      : currentUser.roles.includes('ROLE_UNIT_REPRESENTATIVE')
                        ? (isRtl
                            ? `ممثل الجهة (${currentUser.assignedUnitNameAr || currentUser.assignedUnitCode || 'وحدة معتمدة'})`
                            : `Entity Representative (${currentUser.assignedUnitNameEn || currentUser.assignedUnitCode || 'Unit'})`)
                        : currentUser.roles.includes('ROLE_LEAD_AUDITOR')
                        ? (isRtl ? 'المدقق الرئيس — بوابة تدقيق مقيدة' : 'Lead Auditor — Restricted Portal')
                        : (isRtl
                            ? 'مسؤول جودة — بوابة مقيدة'
                            : 'Quality Officer — Restricted Portal')}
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
              <span>{isRtl ? 'حساب خارج نطاق البوابة التشغيلية المباشرة' : 'Account Outside Direct Operational Portal Scope'}</span>
            </div>
          ) : isPureHealthCenterRep ? (
            <div className="flex gap-2 overflow-x-auto no-scrollbar">
              <button
                type="button"
                aria-current={hcActiveTab === 'submissions' ? 'page' : undefined}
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
                aria-current={hcActiveTab === 'guide' ? 'page' : undefined}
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
          ) : isPureV2UnitRep ? (
            <div className="flex gap-2 overflow-x-auto no-scrollbar" data-testid="v2-rep-nav">
              <button
                type="button"
                aria-current={repSubTab === 'submissions' ? 'page' : undefined}
                data-testid="hc-nav-submissions-tab"
                onClick={() => setRepSubTab('submissions')}
                className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                  repSubTab === 'submissions'
                    ? 'border-indigo-700 text-indigo-800'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <Inbox className="w-4 h-4" />
                <span>
                  {isRtl
                    ? `بوابة تسليمات ${currentUser.assignedUnitNameAr || currentUser.assignedUnitCode || 'الجهة'}`
                    : `${currentUser.assignedUnitNameEn || currentUser.assignedUnitCode || 'Entity'} Submissions`}
                </span>
              </button>

              <button
                type="button"
                aria-current={repSubTab === 'checklist' ? 'page' : undefined}
                data-testid="hc-nav-guide-tab"
                onClick={() => setRepSubTab('checklist')}
                className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap ${
                  repSubTab === 'checklist'
                    ? 'border-indigo-700 text-indigo-800'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <BookOpen className="w-4 h-4" />
                <span>{isRtl ? 'قائمة التحقق والأدلة المعتمدة' : 'Checklist & Evidence Guide'}</span>
              </button>
            </div>
          ) : (
            <div className="flex gap-2 overflow-x-auto no-scrollbar min-w-0 flex-1">
              <button
                type="button"
                aria-current={activeTab === 'dashboard' ? 'page' : undefined}
                data-testid="nav-dashboard-tab"
                onClick={() => setActiveTab('dashboard')}
                className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap shrink-0 ${
                  activeTab === 'dashboard'
                    ? 'border-zu-primary text-zu-primary'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <ShieldCheck className="w-4 h-4" />
                <span>{isRtl ? 'مركز القيادة' : 'Command Center'}</span>
              </button>

              <button
                type="button"
                aria-current={activeTab === 'directory' ? 'page' : undefined}
                data-testid="nav-directory-tab"
                onClick={() => setActiveTab('directory')}
                className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap shrink-0 ${
                  activeTab === 'directory'
                    ? 'border-zu-primary text-zu-primary'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <Building2 className="w-4 h-4" />
                <span>{isRtl ? 'الدليل المؤسسي' : 'Institutional Directory'}</span>
                <span className="text-[11px] bg-indigo-100 text-indigo-800 font-bold px-1.5 py-0.5 rounded-full">
                  {units.length > 0 ? units.filter((u) => isOperationalEntityUnit(u.code, u.unitType)).length : '—'}
                </span>
              </button>

              <button
                type="button"
                aria-current={activeTab === 'audits' ? 'page' : undefined}
                data-testid="nav-audits-tab"
                onClick={() => setActiveTab('audits')}
                className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap shrink-0 ${
                  activeTab === 'audits'
                    ? 'border-zu-primary text-zu-primary'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <ClipboardList className="w-4 h-4" />
                <span>{isRtl ? 'جميع عمليات التدقيق' : 'All Audits'}</span>
                <span className="text-[11px] bg-blue-100 text-blue-700 font-bold px-1.5 py-0.5 rounded-full">
                  {audits.length}
                </span>
              </button>

              {isQualityManager && (
                <button
                  type="button"
                  aria-current={activeTab === 'submissions' ? 'page' : undefined}
                  data-testid="nav-submissions-tab"
                  onClick={() => setActiveTab('submissions')}
                  className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap shrink-0 ${
                    activeTab === 'submissions'
                      ? 'border-zu-primary text-zu-primary'
                      : 'border-transparent text-zu-text-muted hover:text-zu-text'
                  }`}
                >
                  <Inbox className="w-4 h-4" />
                  <span>{isRtl ? 'التسليمات والأدلة' : 'Submissions & Evidence'}</span>
                  {metrics?.submissions && metrics.submissions.incomingSubmittedForReview > 0 && (
                    <span className="text-[11px] bg-indigo-100 text-indigo-800 font-bold px-1.5 py-0.5 rounded-full">
                      {metrics.submissions.incomingSubmittedForReview}
                    </span>
                  )}
                </button>
              )}

              <button
                type="button"
                aria-current={activeTab === 'policies' ? 'page' : undefined}
                data-testid="nav-policies-tab"
                onClick={() => setActiveTab('policies')}
                className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap shrink-0 ${
                  activeTab === 'policies'
                    ? 'border-zu-primary text-zu-primary'
                    : 'border-transparent text-zu-text-muted hover:text-zu-text'
                }`}
              >
                <FileText className="w-4 h-4" />
                <span>{isRtl ? 'السياسات والمعايير' : 'Policies & Standards'}</span>
              </button>

              {isQualityManager && (
                <button
                  type="button"
                  aria-current={activeTab === 'governance' ? 'page' : undefined}
                  data-testid="nav-governance-tab"
                  onClick={() => setActiveTab('governance')}
                  className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap shrink-0 ${
                    activeTab === 'governance'
                      ? 'border-zu-primary text-zu-primary'
                      : 'border-transparent text-zu-text-muted hover:text-zu-text'
                  }`}
                >
                  <Users className="w-4 h-4" />
                  <span>{isRtl ? 'التكليفات والحوكمة' : 'Assignments & Governance'}</span>
                </button>
              )}

              {isQualityManager && (
                <button
                  type="button"
                  aria-current={activeTab === 'system-config' ? 'page' : undefined}
                  data-testid="nav-system-config-tab"
                  onClick={() => setActiveTab('system-config')}
                  className={`px-4 py-3 text-sm font-semibold border-b-2 transition-colors flex items-center gap-2 whitespace-nowrap shrink-0 ${
                    activeTab === 'system-config'
                      ? 'border-zu-primary text-zu-primary'
                      : 'border-transparent text-zu-text-muted hover:text-zu-text'
                  }`}
                >
                  <Settings2 className="w-4 h-4" />
                  <span>{isRtl ? 'إعدادات النظام' : 'System Configuration'}</span>
                </button>
              )}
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
              {isRtl ? 'الحساب غير مفعّل كبوابة تشغيلية مباشرة' : 'Account Outside Direct Operational Portal Scope'}
            </h2>
            <p className="text-xs text-zu-text-muted leading-relaxed mb-4">
              {isRtl
                ? 'يقتصر التشغيل المباشر في البوابة الموحدة على مدير الجودة وممثلي الكليات والمراكز والدوائر المعتمدين وفق ضوابط الحوكمة المؤسسية.'
                : 'Direct operational portal access is restricted to the Quality Manager and authorized Entity Representatives per institutional governance rules.'}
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
        ) : isPureV2UnitRep ? (
          (() => {
            const assignedCode = currentUser?.assignedUnitCode || '';
            const repUnit: OrganizationalUnit | null =
              units.find((u) => u.code.toUpperCase() === assignedCode.toUpperCase()) ||
              (assignedCode
                ? {
                    id: currentUser?.assignedUnitId || assignedCode,
                    code: assignedCode,
                    nameAr: currentUser?.assignedUnitNameAr || assignedCode,
                    nameEn: currentUser?.assignedUnitNameEn || assignedCode,
                    unitType: assignedCode.startsWith('FAC_') ? 'AcademicFaculty' : 'ServiceUnit',
                    parentUnitId: null
                  }
                : null);

            const resolution = resolveEntityWorkspace(
              repUnit ?? assignedCode,
              repUnit ? [repUnit] : units
            );

            if (resolution.status !== 'resolved') {
              return (
                <UnmappedEntityWorkspace
                  unitCode={resolution.unitCode}
                  reason={resolution.reason}
                  isRtl={isRtl}
                />
              );
            }

            const DedicatedWorkspace = resolution.definition.component;
            return (
              <DedicatedWorkspace
                unit={resolution.unit}
                lang={lang}
                isQualityManager={false}
                isRepresentative={true}
                currentUser={currentUser}
                audits={audits}
                subTab={repSubTab}
                onSubTabChange={setRepSubTab}
              />
            );
          })()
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

        {/* Tab 1: Quality Manager Command Center (Single Primary Landing Page) */}
        {activeTab === 'dashboard' && (
          <div className="space-y-6">
            {isQualityManager && (
              <QmCommandCenter
                isRtl={isRtl}
                audits={audits}
                legacyMetrics={metrics}
                loadingAuditId={loadingAuditId}
                onUrgentReview={handleUrgentReview}
                onNavigateTab={navigateQmTab}
                onDrilldownAudits={(status, unitId) => {
                  if (unitId) setFilterUnitId(unitId);
                  handleDrilldownFromDashboard(status || '');
                }}
                onOpenEntityWorkspace={(unitId, expCode) => {
                  setSelectedWorkspaceUnitId(unitId);
                  setSelectedWorkspaceEntityCode(expCode);
                  setDirectoryView('workspaces');
                  setActiveTab('directory');
                }}
                onScheduleAudit={(unitId) => openScheduleModal(unitId)}
                onOpenAuditDetails={openAuditDetails}
                onOpenEvidenceWorkspace={setActiveAuditForEvidence}
                onOpenFindings={setAuditForFindings}
                onOpenReport={setAuditForReport}
              />
            )}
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

        {/* Tab: Submissions & Evidence Oversight (Distinct Domain Views) */}
        {activeTab === 'submissions' && isQualityManager && (
          <div className="space-y-4">
            <div className="bg-white rounded-xl border border-zu-border p-2 flex flex-wrap gap-2 shadow-xs">
              <button
                type="button"
                data-testid="submissions-subtab-incoming"
                onClick={() => setSubmissionsView('incoming')}
                className={`px-3 py-2 rounded-lg text-xs font-bold inline-flex items-center gap-1.5 transition-colors ${
                  submissionsView === 'incoming' ? 'bg-zu-primary text-white' : 'text-zu-text-muted hover:bg-slate-100'
                }`}
              >
                <Inbox className="w-3.5 h-3.5" />
                <span>{isRtl ? 'التسليمات الواردة والمراجعة' : 'Incoming Submissions'}</span>
              </button>
              <button
                type="button"
                data-testid="submissions-subtab-evidence"
                onClick={() => {
                  setSubmissionsView('evidence');
                  if (!crossEntityEvidence) {
                    setLoadingCrossEvidence(true);
                    fetchV2EvidenceOverview()
                      .then(setCrossEntityEvidence)
                      .catch(() => setCrossEntityEvidence(null))
                      .finally(() => setLoadingCrossEvidence(false));
                  }
                }}
                className={`px-3 py-2 rounded-lg text-xs font-bold inline-flex items-center gap-1.5 transition-colors ${
                  submissionsView === 'evidence' ? 'bg-zu-primary text-white' : 'text-zu-text-muted hover:bg-slate-100'
                }`}
              >
                <FolderOpen className="w-3.5 h-3.5" />
                <span>{isRtl ? 'إشراف الأدلة والنواقص المؤسسية' : 'Cross-Entity Evidence & Missing Items'}</span>
              </button>
            </div>

            {submissionsView === 'incoming' ? (
              <QmIncomingSubmissionsView
                isRtl={isRtl}
                onSubmissionsChanged={() => loadData()}
              />
            ) : (
              <div className="bg-white rounded-xl border border-zu-border p-6 shadow-xs space-y-4">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div>
                    <h2 className="text-base font-bold text-zu-text">
                      {isRtl ? 'الإشراف المؤسسي على الأدلة والفحص الأمني' : 'Institutional Evidence & Security Scan Oversight'}
                    </h2>
                    <p className="text-xs text-zu-text-muted">
                      {isRtl
                        ? 'متابعة حالة الأدلة المرفوعة، البصمة الرقمية، ونواقص الأدلة عبر جميع الجهات بشكل منفصل عن مسار التسليمات.'
                        : 'Track uploaded evidence integrity, security scan gates, and missing evidence across entities independently of submissions.'}
                    </p>
                  </div>
                  <button
                    type="button"
                    onClick={() => {
                      setLoadingCrossEvidence(true);
                      fetchV2EvidenceOverview()
                        .then(setCrossEntityEvidence)
                        .finally(() => setLoadingCrossEvidence(false));
                    }}
                    className="px-3 py-1.5 rounded-lg border border-zu-border text-xs font-semibold hover:bg-slate-50 inline-flex items-center gap-1.5"
                  >
                    <RefreshCw className={`w-3.5 h-3.5 ${loadingCrossEvidence ? 'animate-spin' : ''}`} />
                    <span>{isRtl ? 'تحديث' : 'Refresh'}</span>
                  </button>
                </div>

                {crossEntityEvidence && (
                  <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 text-xs">
                    <div className="p-3 rounded-lg bg-slate-50 border border-slate-200">
                      <div className="text-zu-text-muted">{isRtl ? 'وثائق الأدلة' : 'Documents'}</div>
                      <div className="text-lg font-bold text-zu-text">{crossEntityEvidence.totalDocuments}</div>
                    </div>
                    <div className="p-3 rounded-lg bg-emerald-50 border border-emerald-200">
                      <div className="text-emerald-800">{isRtl ? 'النسخ المفحوصة' : 'Verified Versions'}</div>
                      <div className="text-lg font-bold text-emerald-700">{crossEntityEvidence.totalVerifiedVersions}</div>
                    </div>
                    <div className="p-3 rounded-lg bg-amber-50 border border-amber-200">
                      <div className="text-amber-800">{isRtl ? 'تدقيقات ذات نواقص' : 'Audits with Gaps'}</div>
                      <div className="text-lg font-bold text-amber-700">{crossEntityEvidence.missingEvidenceAudits.length}</div>
                    </div>
                    <div className="p-3 rounded-lg bg-rose-50 border border-rose-200">
                      <div className="text-rose-800">{isRtl ? 'بنود ناقصة' : 'Missing Items'}</div>
                      <div className="text-lg font-bold text-rose-700">{crossEntityEvidence.totalMissingQuestions}</div>
                    </div>
                  </div>
                )}

                <div className="space-y-2">
                  {audits.map((a) => (
                    <div key={a.id} className="p-3 rounded-lg border border-zu-border flex flex-wrap items-center justify-between gap-2 text-xs">
                      <div>
                        <span className="font-bold text-zu-text">{isRtl ? a.organizationalUnitNameAr : a.organizationalUnitNameEn}</span>
                        <span className="ms-2 font-mono text-zu-primary">{a.standardCode}</span>
                        <span className="ms-2 text-zu-text-muted">({a.currentStatus})</span>
                      </div>
                      <button
                        type="button"
                        onClick={() => setActiveAuditForEvidence(a)}
                        className="px-3 py-1.5 rounded-lg bg-zu-primary text-white font-semibold hover:bg-zu-primary-dark"
                      >
                        {isRtl ? 'فتح ساحة الأدلة' : 'Open Evidence Workspace'}
                      </button>
                    </div>
                  ))}
                </div>
              </div>
            )}
          </div>
        )}

        {/* Tab: Policies & Standards (Two Clearly Separated Sub-Tabs) */}
        {activeTab === 'policies' && (
          <div className="space-y-4">
            <div className="bg-white rounded-xl border border-zu-border p-2 flex flex-wrap gap-2 shadow-xs">
              <button
                type="button"
                data-testid="policies-subtab-registry"
                onClick={() => setPoliciesView('policies')}
                className={`px-3 py-2 rounded-lg text-xs font-bold inline-flex items-center gap-1.5 transition-colors ${
                  policiesView === 'policies' ? 'bg-zu-primary text-white' : 'text-zu-text-muted hover:bg-slate-100'
                }`}
              >
                <FileText className="w-3.5 h-3.5" />
                <span>{isRtl ? 'السياسات والإجراءات' : 'Policies & Procedures'}</span>
              </button>
              <button
                type="button"
                data-testid="policies-subtab-standards"
                onClick={() => setPoliciesView('standards')}
                className={`px-3 py-2 rounded-lg text-xs font-bold inline-flex items-center gap-1.5 transition-colors ${
                  policiesView === 'standards' ? 'bg-zu-primary text-white' : 'text-zu-text-muted hover:bg-slate-100'
                }`}
              >
                <BookOpen className="w-3.5 h-3.5" />
                <span>{isRtl ? 'المعايير القياسية المرجعية (ISO)' : 'ISO Reference Standards'}</span>
                <span className="text-[11px] bg-slate-100 text-slate-700 font-bold px-1.5 py-0.5 rounded-full">
                  {standards.length}
                </span>
              </button>
            </div>

            {policiesView === 'policies' ? (
              <PolicyManagerView
                isQualityManager={isQualityManager}
                isRtl={isRtl}
                audits={audits}
                standards={standards}
                units={units}
                assignedUnitCode={currentUser?.assignedUnitCode || null}
              />
            ) : (
              <StandardsCatalogView
                standards={standards}
                isRtl={isRtl}
                isQualityManager={isQualityManager}
                onRefreshStandards={() => loadData()}
              />
            )}
          </div>
        )}

        {/* Tab: Assignments & Governance (Unified View + Quick Section Filters) */}
        {activeTab === 'governance' && isQualityManager && (
          <div className="space-y-6">
            <div className="bg-white rounded-xl border border-zu-border p-2 flex flex-wrap gap-2 shadow-xs">
              <button
                type="button"
                data-testid="nav-governance-all-tab"
                onClick={() => setGovernanceView('all')}
                className={`px-3 py-2 rounded-lg text-xs font-bold transition-colors ${
                  governanceView === 'all' ? 'bg-zu-primary text-white' : 'text-zu-text-muted hover:bg-slate-100'
                }`}
              >
                {isRtl ? 'الكل — لوحة التكليفات الموحدة' : 'All — Unified Assignments'}
              </button>
              <button
                type="button"
                data-testid="nav-unit-reps-tab"
                onClick={() => setGovernanceView('unit-reps')}
                className={`px-3 py-2 rounded-lg text-xs font-bold transition-colors ${
                  governanceView === 'unit-reps' ? 'bg-zu-primary text-white' : 'text-zu-text-muted hover:bg-slate-100'
                }`}
              >
                {isRtl ? 'ممثلو الكليات والجهات' : 'College & Unit Representatives'}
              </button>
              <button
                type="button"
                data-testid="nav-quality-officers-tab"
                onClick={() => setGovernanceView('quality-officers')}
                className={`px-3 py-2 rounded-lg text-xs font-bold transition-colors ${
                  governanceView === 'quality-officers' ? 'bg-zu-primary text-white' : 'text-zu-text-muted hover:bg-slate-100'
                }`}
              >
                {isRtl ? 'مسؤولو الجودة والتكليف' : 'Quality Officers'}
              </button>
              <button
                type="button"
                data-testid="nav-submission-officer-tab"
                onClick={() => setGovernanceView('hc-rep')}
                className={`px-3 py-2 rounded-lg text-xs font-bold transition-colors ${
                  governanceView === 'hc-rep' ? 'bg-zu-primary text-white' : 'text-zu-text-muted hover:bg-slate-100'
                }`}
              >
                {isRtl ? 'ممثل المركز الصحي' : 'Health Center Representative'}
              </button>
            </div>

            {(governanceView === 'all' || governanceView === 'unit-reps') && (
              <UnitRepresentativesSection isRtl={isRtl} />
            )}
            {(governanceView === 'all' || governanceView === 'quality-officers') && (
              <QualityOfficerSection isRtl={isRtl} onChanged={() => loadData()} />
            )}
            {(governanceView === 'all' || governanceView === 'hc-rep') && (
              <HealthCenterRepSection isRtl={isRtl} />
            )}
          </div>
        )}

        {/* Tab: System Configuration (QM Technical Governance) */}
        {activeTab === 'system-config' && isQualityManager && (
          <SystemConfigurationView isRtl={isRtl} isQualityManager={isQualityManager} />
        )}

        {/* Tab: Institutional Directory (Operational Directory 23 + Organizational Hierarchy 25) */}
        {activeTab === 'directory' && (
          <div className="space-y-4">
            <div className="bg-white rounded-xl border border-zu-border p-2 flex flex-wrap items-center justify-between gap-2 shadow-xs">
              <div className="flex flex-wrap gap-2">
                <button
                  type="button"
                  data-testid="nav-v2-entities-tab"
                  onClick={() => setDirectoryView('workspaces')}
                  className={`px-3 py-2 rounded-lg text-xs font-bold inline-flex items-center gap-1.5 transition-colors ${
                    directoryView === 'workspaces' ? 'bg-zu-primary text-white' : 'text-zu-text-muted hover:bg-slate-100'
                  }`}
                >
                  <ListTree className="w-3.5 h-3.5" />
                  <span>
                    {isRtl
                      ? `الدليل التشغيلي ومساحات العمل (${units.length > 0 ? units.filter((u) => isOperationalEntityUnit(u.code, u.unitType)).length : '—'})`
                      : `Operational Directory & Workspaces (${units.length > 0 ? units.filter((u) => isOperationalEntityUnit(u.code, u.unitType)).length : '—'})`}
                  </span>
                </button>
                <button
                  type="button"
                  data-testid="nav-units-hierarchy-tab"
                  onClick={() => setDirectoryView('hierarchy')}
                  className={`px-3 py-2 rounded-lg text-xs font-bold inline-flex items-center gap-1.5 transition-colors ${
                    directoryView === 'hierarchy' ? 'bg-zu-primary text-white' : 'text-zu-text-muted hover:bg-slate-100'
                  }`}
                >
                  <Building2 className="w-3.5 h-3.5" />
                  <span>
                    {isRtl
                      ? `الهيكل التنظيمي المعتمد (${units.length})`
                      : `Organizational Hierarchy (${units.length})`}
                  </span>
                </button>
              </div>
              <div className="text-[11px] text-zu-text-muted px-2">
                {isRtl
                  ? '23 جهة تشغيلية + 2 وحدتان هيكليتان = 25 سجلاً تنظيمياً'
                  : '23 operational entities + 2 structural units = 25 organizational records'}
              </div>
            </div>

            {directoryView === 'workspaces' && (
              <V2EntityWorkspace
                lang={lang}
                isQualityManager={isQualityManager}
                units={units}
                audits={audits}
                initialEntityCode={selectedWorkspaceEntityCode}
                initialUnitId={selectedWorkspaceUnitId}
                onReturnToCommandCenter={() => setActiveTab('dashboard')}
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

            {directoryView === 'hierarchy' && (
          <div className="bg-white rounded-xl border border-zu-border shadow-xs p-6">
            <div className="flex flex-wrap items-center justify-between gap-3 mb-6">
              <div>
                <h2 className="text-base font-bold text-zu-text">
                  {isRtl ? 'الهيكل المؤسسي المعتمد لجامعة الزرقاء' : 'Zarqa University Approved Organizational Units'}
                </h2>
                <p className="text-xs text-zu-text-muted">
                  {isRtl ? 'التدرج الهرمي للوحدات التنظيمية في جامعة الزرقاء ومسؤولو الجودة والتكليف المعتمدون' : 'Hierarchical organizational chart, assigned Quality Officers, and institutional operational scope'}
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
