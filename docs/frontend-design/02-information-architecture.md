# ZU-ISO-System — Information Architecture & Navigation Structure

> **Document ID:** `FRONTEND-DOC-02`  
> **Status:** Preliminary Design Baseline — Pending User Review & Confirmation  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Skill Authorities:** `requirements-analysis`, `react-development`, `arabic-rtl-engineering`

---

## 1. Global Navigation Architecture

The **ZU-ISO-System** information architecture organizes institutional quality management into structured, discoverable operational domains. It employs a persistent **Two-Tier Layout Shell**:

1. **Persistent Global Top Header:** Institutional identity, active academic cycle indicator, global search command palette, system notifications, language toggle, and user profile/role switcher.
2. **Side Navigation Drawer (Collapsible):** Context-aware, role-filtered navigation grouped into operational domains.

```mermaid
flowchart TD
    Shell["Universal Shell (Header + Sidebar)"]

    Shell --> Nav1["1. Dashboard (/dashboard)"]
    Shell --> Nav2["2. Audits Hub (/audits)"]
    Shell --> Nav3["3. Evidence Repository (/evidence)"]
    Shell --> Nav4["4. Findings & CARs (/findings)"]
    Shell --> Nav5["5. ISO Standards Browser (/standards)"]
    Shell --> Nav6["6. Governance & Units (/governance)"]
    Shell --> Nav7["7. Institutional Reports (/reports)"]
    Shell --> Nav8["8. System Administration (/admin)"]

    Nav2 --> AuditWorkspace["/audits/:auditId (Workspace Split-Pane)"]
    Nav3 --> DocDetail["/evidence/:documentId (Version History & Hash Trace)"]
    Nav6 --> Officers["/governance/officers (QM Appointment Console)"]
    Nav6 --> Units["/governance/units (ZU Hierarchy Tree)"]
```

---

## 2. Complete Page & Route Inventory

| Path | Screen Title (Arabic / English) | Primary Target Roles | Core Purpose |
| :--- | :--- | :--- | :--- |
| `/login` | تسجيل الدخول إلى النظام<br>Portal Authentication | All Users | Form-based login, institutional SSO entry point, system notices. |
| `/dashboard` | لوحة المتابعة التشغيلية<br>Operational Dashboard | All Roles (Adaptive) | Role-tailored metrics, active audit cards, pending task queue, upcoming deadlines. |
| `/audits` | سجل عمليات التدقيق<br>Audit Engagements Hub | All Roles | Filterable table of audit cycles, scopes, lead auditors, and progress stages. |
| `/audits/:auditId` | بيئة عمل التدقيق<br>Audit Engagement Workspace | Auditors, Officers, QM | Core split-pane workspace: Clause checklist, document viewer, AI advisory card, finding logger. |
| `/evidence` | مستودع الوثائق والأدلة<br>Institutional Evidence Library | Officers, Auditors, QM | Document catalogue, category filtering, upload entry point, verification status. |
| `/evidence/:documentId` | سجل إصدارات الوثيقة والتتبع<br>Document Version Traceability | All with Scope | Version history timeline, SHA-256 integrity fingerprints, audit mappings, validation logs. |
| `/findings` | سجل حالات عدم المطابقة والإجراءات التصحيحية<br>Audit Findings & CARs Hub | All Roles | Listing of Major/Minor non-conformances, response deadlines, and verification statuses. |
| `/findings/:findingId` | تفاصيل الإجراء التصحيحي<br>Corrective Action Detail | Assigned Officers/Auditors | Root-cause analysis submission, corrective evidence attachment, and closure verification. |
| `/standards` | معايير الجودة الدولية وبنود الامتثال<br>ISO Standards & Clauses | All Users | Interactive clause tree for ISO 9001:2015 and ISO 21001:2018 (flagged: edition/scope requires verification against official university requirements) with guidance notes. |
| `/governance/officers` | إدارة وضباط الجودة للكليات والمراكز<br>Quality Officer Appointments | **Quality Manager Solely** | Unit directory, appointment modal, mandatory handover reasoning, historical appointment logs. |
| `/governance/units` | الهيكل التنظيمي للجامعة<br>ZU Organizational Hierarchy | All (Read) / QM (Admin) | Tree-browser of Colleges, Directorates, Research Centers, Facilities, and Departments. |
| `/reports` | التقارير الإحصائية والمؤشرات<br>Compliance Analytics & Reports | Executive, QM, Deans | Audit completion rates, clause compliance heatmaps, recurring finding analytics. |
| `/profile` | الملف الشخصي والتفضيلات<br>User Profile & Settings | All Users | Contact information, language preference, notification subscriptions, session management. |
| `/admin` | إدارة النظام والبنية التحتية<br>Platform Administration | **System Admin Solely** | Service health, audit trail database query logs, backup verification. Barred from quality rules. |

---

## 3. Persistent Header Specification

```
[RTL - Arabic Default View]
┌────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ [≡] 🏛️ جامعة الزرقاء — نظام إدارة وتدقيق الجودة (ISO) | [🔍 بحث سريع... Ctrl+K]  [🌐 English] [🔔(3)] [👤 د. أحمد (مدير الجودة) ▼] │
└────────────────────────────────────────────────────────────────────────────────────────────────────────┘

[LTR - English Flipped View]
┌────────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ [≡] 🏛️ Zarqa University — ISO Audit System | [🔍 Quick Search... Ctrl+K]  [🌐 العربية] [🔔(3)] [👤 Dr. Ahmad (Quality Mgr) ▼] │
└────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

### Header Components
1. **Sidebar Collapse Toggle (`[≡]`):** Toggles between expanded sidebar (240px) and compact icon rail (64px).
2. **Institutional Identity:** University crest placeholder + "جامعة الزرقاء — نظام إدارة وتدقيق الجودة" ("Zarqa University — ISO Audit & Evidence Management").
3. **Global Search Command Palette (`Ctrl+K` / `Cmd+K`):** Instant fuzzy-search across audits, document codes, ISO clauses, and organizational units.
4. **Bilingual Switcher:** Explicit one-click toggle displaying the target language name in its native script:
   - In Arabic mode: displays `🌐 English`.
   - In English mode: displays `🌐 العربية`.
5. **Notification Bell (`[🔔]`):** Unread counter badge; opens flyout tray showing recent state transitions, pending reviews, and appointment actions.
6. **User Profile Dropdown (`[👤]`):**
   - Displays user's full name, active institutional role badge (`ROLE_QUALITY_MANAGER`, etc.), and organizational unit scope.
   - Menu items: My Profile, Language & Preferences, Audit Trail History, Sign Out.

---

## 4. Breadcrumb Navigation System

Every deep page features an accessible, structured breadcrumb path beneath the header.

### Formatting Rules:
- In RTL (Arabic): flows right-to-left separated by `<span class="icon-directional">◀</span>`.
- In LTR (English): flows left-to-right separated by `<span class="icon-directional">▶</span>`.
- All breadcrumb items except the current page are interactive links. The current page has `aria-current="page"`.

### Example Hierarchies:
- **Audit Requirement:**  
  `الرئيسية ◀ سجل عمليات التدقيق ◀ تدقيق كلية تكنولوجيا المعلومات 2026 ◀ البند 8.5.1 ضبط تقديم الخدمات`  
  `Home ▶ Audits Hub ▶ IT Faculty Annual Audit 2026 ▶ Clause 8.5.1 Control of Service Provision`
- **Document Version Traceability:**  
  `الرئيسية ◀ مستودع الوثائق ◀ محضر اجتماع لجنة المناهج ◀ سجل الإصدارات والتحقق (الإصدار 2)`  
  `Home ▶ Evidence Library ▶ Curriculum Minutes ◀ Version Traceability (v2)`
- **Officer Appointment:**  
  `الرئيسية ◀ حوكمة الجودة ◀ ضباط الجودة ◀ تعيين ضابط جودة: كلية التمريض`  
  `Home ▶ Quality Governance ▶ Quality Officers ▶ Appoint Officer: Faculty of Nursing`

---

## 5. Responsive Navigation Behavior

```mermaid
flowchart LR
    subgraph Desktop["Desktop (> 1200px)"]
        D1["Full Sidebar (240px)\nExpanded text labels\nBadge counters visible"]
    end

    subgraph Tablet["Tablet (768px - 1199px)"]
        T1["Icon Rail (64px)\nTooltips on hover/focus\nExpands on drawer toggle"]
    end

    subgraph Mobile["Mobile (< 768px)"]
        M1["Hidden Sidebar (Drawer Overlay)\nBottom Navigation Bar for 4 key views\n(Dashboard, Audits, Evidence, Notifications)"]
    end
```

- **Narrow Workspace Protection:** For the audit workspace split-pane, when the viewport drops below `1024px`, the layout transitions from side-by-side columns to an **interactive segmented toggle bar** (`[عرض البنود والامتثال] | [عرض الوثيقة والملاحظات]`), allowing the user to toggle between full-width checklist and full-width document viewer without losing scroll position or state.

