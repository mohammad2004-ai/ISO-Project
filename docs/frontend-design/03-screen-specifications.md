# ZU-ISO-System — Screen Specifications Catalog

> **Document ID:** `FRONTEND-DOC-03`  
> **Status:** Refined Preliminary Design Baseline — Pending User Review & Confirmation  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Skill Authorities:** `requirements-analysis`, `react-development`, `arabic-rtl-engineering`, `wcag-audit-patterns`

---

## 1. Specification Methodology

Each screen specification defines layout regions, actions, field validation rules, workflow state bindings, bilingual behaviors, accessibility criteria, and backend API dependencies.

All data, user names, and metrics shown in this document are **clearly labeled illustrative placeholders** (`[MOCK DATA]`) and do not represent confirmed institutional records.

---

## 2. Screen Specifications Catalog

### Screen 1: Institutional Login (`/login`)
- **Purpose & Intended Roles:** Public entry point for all university users (Quality Manager, Officers, Auditors, Deans, Admins) to authenticate.
- **Information Hierarchy:**
  1. Zarqa University header & ISO system subtitle.
  2. Bilingual login card with language toggle in top corner.
  3. Credential entry form (Username/Staff ID & Password).
  4. Institutional SSO authentication button (Microsoft 365 / Entra ID).
  5. Official security notice regarding audit confidentiality.
- **Main Layout:** Centered elevated card (`max-w-md`) over a calm neutral canvas (`#F8FAFC`).
- **Primary Action:** "تسجيل الدخول" / "Sign In" (Submits credentials).
- **Secondary Actions:** "الدخول عبر حساب الجامعة الموحد (SSO)" / "Sign in with University SSO", "نسيت كلمة المرور" / "Forgot Password".
- **Fields & Validation Messages:**
  - `Username / Staff ID`: Required, trimmed string. Error: "الرجاء إدخال الرقم الوظيفي أو اسم المستخدم" / "Please enter your staff ID or username".
  - `Password`: Required, minimum 8 characters. Error: "كلمة المرور مطلوبة" / "Password is required".
- **Workflow / Auth States:** Initial, Submitting (button spinner), Invalid Credentials (`401 Unauthorized` alert banner), Account Locked alert.
- **Responsive Behavior:** Full viewport centered on desktop; edge-to-edge card with 16px margin on mobile.
- **Arabic / English Behavior:** RTL layout flips form label alignment (`text-align: start`), lock/user icons mirror if directional.
- **Accessibility:** Inputs have explicit `<label>`, `autocomplete="username"`, `aria-describedby` for validation errors.
- **Backend Dependencies:** `POST /api/v1/auth/login`, `GET /api/v1/auth/me`.

---

### Screen 2: Main Dashboard (`/dashboard`)
- **Purpose & Intended Roles:** Central operational hub. Adapts dynamically to the authenticated user's role and unit scope.
- **Information Hierarchy:**
  1. Top Banner: Greeting, user role badge, active organizational unit, active academic year/audit cycle.
  2. Metric Cards Strip (4 KPI cards):
     - Active Audits count.
     - Evidence Documents submitted & validated.
     - Open Findings / Non-Conformances (CARs).
     - Approaching Deadlines (< 7 days).
  3. Main Body Split:
     - Start Side (60%): "مهام التدقيق الحالية" ("Active Audit Workflows") data list with stage badges.
     - End Side (40%): "صندوق المهام والإجراءات العاجلة" ("Action Required Queue") — pending approvals, reviews, or responses.
  4. Quick Links: ISO Standards browser, recent evidence uploads.
- **Primary Action:** Click any audit card to enter the workspace (`/audits/:id`).
- **Secondary Actions:** "تصفية المهام حسب الحالة" ("Filter tasks by status"), "تصدير ملخص الأداء" ("Export Performance Summary").
- **Workflow States:** Reflects real-time aggregated counts across `Draft`, `EvidenceCollection`, `EvidenceReview`, `Assessment`, `QualityReview`, `Closed`.
- **Responsive Behavior:** Stacks into single column on screens < 1024px; metric cards fold into a 2x2 grid on tablet, 1x4 list on mobile.
- **Arabic / English Behavior:** Numbers format with appropriate localized numbering or standard Arabic-Indic / Western digits as per user preference; progress bar fills right-to-left in RTL.
- **Accessibility:** Metric cards have `role="region"`, `aria-label="إحصائيات التدقيق"`; badge counts announced by screen readers.
- **Backend Dependencies:** `GET /api/v1/dashboard/metrics`, `GET /api/v1/dashboard/tasks`.

---

### Screen 3: Audit List & Filtering Hub (`/audits`)
- **Purpose & Intended Roles:** Comprehensive registry of all institutional audit engagements across Zarqa University. Accessible by all roles, filtered by authorized scope.
- **Information Hierarchy:**
  1. Page Header: Title, total audit counter, "جدولة تدقيق جديد" ("Schedule New Audit") button (Quality Manager only).
  2. Filter Toolbar:
     - Search input (Audit code, unit name).
     - Dropdown: Organizational Unit (College of IT, Faculty of Nursing, etc.).
     - Dropdown: ISO Standard (ISO 9001:2015, ISO 21001:2018 [Flagged: edition/scope requires institutional verification]).
     - Dropdown: Workflow Status (Draft, EvidenceCollection, etc.).
     - Date Range Picker (Academic cycle).
  3. Data Table:
     - Columns: Audit Code, Unit Name, ISO Standard, Lead Auditor, Current Status Badge, Evidence Completion Meter, Dates, Actions.
  4. Pagination Bar: Rows per page (10, 25, 50), page selector, total item counter.
- **Primary Action:** Click row or "عرض بيئة التدقيق" ("Open Workspace") to navigate to `/audits/:id`.
- **Secondary Actions:** "تصدير السجل إلى Excel" ("Export Registry to Excel"), "إعادة تعيين المرشحات" ("Reset Filters").
- **Empty States:** When no audits match filters: Illustration icon, "لم يتم العثور على عمليات تدقيق مطابقة للمدخلات" ("No audit engagements match the selected criteria"), "إعادة ضبط التصفية" button.
- **Accessibility:** Data table contains `<caption>`, `<th scope="col">`, `aria-sort` on sortable columns.
- **Backend Dependencies:** `GET /api/v1/audits?page=1&pageSize=10&unitId=...&status=...`.

---

### Screen 4: Audit Workspace Split-Pane Layout (`/audits/:id`)
- **Purpose & Intended Roles:** The core operational workspace where Quality Officers upload and map evidence, Auditors evaluate sufficiency and log findings, and Quality Managers review and transition workflow states.
- **Split-Pane Architecture & Resizing Rules:**
  - **Default Ratio:** **45% Checklist Tree (Start Side) / 55% Document Viewer (End Side)**.
  - **Divider Mechanism:** 6px interactive vertical splitter bar with visual grabber dots.
  - **Draggable & Keyboard Resizable:** Mouse/touch dragging allows free resizing clamped between **Minimum Bounds**:
    - Minimum Checklist Pane Width: `320px`.
    - Minimum Document Viewer Width: `420px`.
  - **Keyboard Control:** Focusing the splitter bar enables arrow key resizing (`Left Arrow` / `Right Arrow` resizes in 5% increments; `Home` resets to 45/55).
  - **Narrow Viewport Adaptive Behavior (< 1024px):**
    - The split-pane transforms automatically into a **Segmented Tab Bar**:
      `[ 📋 قائمة بنود المعيار (Checklist) ] | [ 📄 عارض الوثيقة والتقييم (Viewer & Review) ]`
    - Both panes render at 100% full width; toggling between tabs preserves active scroll positions, document zoom level, selected clause, and unsaved auditor draft text.
- **Information Hierarchy:**
  1. Sticky Workspace Header:
     - Audit Title (`[MOCK] تدقيق الجودة السنوي — كلية تكنولوجيا المعلومات 2026`).
     - Current State Badge (`EvidenceReview`).
     - Workflow Transition Dropdown & Action Button (Authorized roles only).
     - Audit Summary Drawer Toggle (Dates, Assigned Auditors, Unit Quality Officer).
  2. **Pane 1 (Start Side): ISO Clause Checklist & Evidence Map:**
     - Quick clause search filter.
     - Expandable hierarchical accordion tree: Chapters → Clauses (e.g., 4.1, 8.5.1) → Specific Requirements.
     - Requirement Row: Monospace Clause Code (`dir="ltr"`), Localized Title, Mandatory Flag Tag, Linked Evidence Pill Badges (`v1 [Passed]`, `v2 [Pending]`), Sufficiency Status Pill.
  3. **Pane 2 (End Side): Document Viewer & Auditor Workbench:**
     - Active Document Header: Title, Version Selector Dropdown (`v2 - Current`, `v1 - Archive`), Uploader Identity, Upload Timestamp, Full SHA-256 Hash (`span dir="ltr"` with copy button).
     - Technical Validation Status Badge: `[ 🛡 سليم ومتحقق منه (Passed) ]` vs `[ ⏳ قيد الفحص (Pending) ]` vs `[ 🛑 محجوز أمنياً (Quarantined) ]`.
     - Embedded Secure PDF / Document Streaming Viewer (Zoom, Page Navigator, Text Highlight).
     - **Collapsible AI Advisory Card (Component 3.4):**
       - Prominent Dual-Language Header Banner:
         Arabic: *"توصية استشارية من الذكاء الاصطناعي — لا تمثل قرار امتثال نهائيًا."*
         English: *"AI Advisory — Not a Final Compliance Decision."*
       - Expand / Collapse Chevron Toggle (Persists user's preference in session).
       - Advisory Match Score, Matched Text Excerpts with Page Citations, Flagged Potential Gaps, and Model Limitations Notice.
       - Stamped explicitly as `[MOCK DATA — ADVISORY ONLY]`.
     - **Human Auditor Decision Box (Sole Legal Compliance Authority):**
       - Sufficiency Radios: `Sufficient [ ● ]` / `Partially Sufficient [ ◐ ]` / `Insufficient [ ○ ]` / `Not Applicable`.
       - Auditor Mandatory Justification Notes (Textarea).
       - Action Buttons: "حفظ تقييم البند" ("Save Clause Evaluation"), "تسجيل حالة عدم مطابقة (CAR)" ("Log Non-Conformance Finding").
- **Backend Dependencies:** `GET /api/v1/audits/:id`, `GET /api/v1/audits/:id/checklist`, `POST /api/v1/evidence/mappings/:id/review`, `POST /api/v1/audits/:id/transitions`.

---

### Screen 5: Evidence Upload & Ingestion Drawer (`/evidence/upload`)
- **Purpose & Intended Roles:** Allows Quality Officers (and authorized unit contributors) to upload evidence documents and initiate the technical validation pipeline.
- **Information Hierarchy:**
  1. Slide-over drawer header: "رفع وثيقة دعم كدليل امتثال" / "Upload Supporting Evidence Document".
  2. Target Requirement Context Banner: Displays targeted ISO clause (e.g., `ISO 9001:2015 Clause 8.5.1`).
  3. Drag-and-Drop Dropzone:
     - Supported formats: PDF, DOCX, XLSX, PNG, JPG (Max 50MB).
     - File selection button, live file size indicator.
  4. Document Metadata Form:
     - Document Code / Reference (e.g., `DOC-IT-CURR-2026-01`).
     - Document Title (e.g., `محضر اجتماع لجنة الخطط والمناهج رقم 4`).
     - Category Dropdown (Meeting Minutes, Curriculum Plan, Survey Result, Certificate).
     - Revision / Submission Reason (Mandatory).
  5. Security & Technical Pipeline Notice:
     - "سيتم توليد بصمة SHA-256 المشفرة فور الاستلام وإخضاع الملف للفحص الفني والأمني قبل اعتماده."
- **Primary Action:** "تأكيد الرفع واحتساب البصمة المشفرة" ("Upload & Fingerprint").
- **Secondary Action:** "إلغاء" ("Cancel").
- **Validation Rules:**
  - File presence: Required. File size <= 50MB. Disallowed extensions rejected client-side before stream.
  - Revision reason: Required, minimum 10 characters.
- **Workflow State:** Form → Uploading (Progress bar with % and transfer rate) → Hashing (SHA-256 in progress) → Enqueued in Quarantine (`PendingValidation`).
- **Backend Dependencies:** `POST /api/v1/evidence/upload` (Multipart stream).

---

### Screen 6: Evidence Version History & Traceability (`/evidence/:documentId`)
- **Purpose & Intended Roles:** Complete legal and forensic audit trail of all historical versions of a specific evidence document. Accessible by all scoped roles.
- **Information Hierarchy:**
  1. Header: Document Code, Document Title, Owning Unit, Total Versions Count (`3 إصدارات`).
  2. Vertical Timeline of Versions (Latest at top):
     - Version Node (`الإصدار v3 - الحالي`, `الإصدار v2`, `الإصدار v1`).
     - Metadata Strip: Uploader Name & Role, Upload Timestamp (UTC + Local), Revision Reason.
     - Cryptographic Fingerprint Box: Full SHA-256 hash in monospace `<span dir="ltr">` with one-click "نسخ البصمة" ("Copy Hash") button.
     - Technical Validation Status Badge: `Passed` (Clean), `Quarantined`, or `Failed`.
     - Linked Audits Badge List: Which audits and clauses reference this specific version.
     - Action Buttons: "تحميل آمن" ("Secure Download"), "عرض الوثيقة" ("Inspect Document").
  3. Version Comparison Tool: Select any two versions to inspect metadata diffs and auditor notes.
- **Primary Action:** Download or view a specific historical version.
- **Backend Dependencies:** `GET /api/v1/evidence/:documentId/versions`.

---

### Screen 7: Quality Officer Appointment & Task-by-Task Handover Console (`/governance/officers`)
- **Purpose & Intended Roles:** **Exclusively accessible to the Quality Manager.** Appoints, replaces, and administers manual task-by-task handover of open audit work across organizational units.
- **Governance Principles & Handover Policy:**
  - In accordance with the user's confirmed choice, handover is **not an uninspected automatic bulk transfer or grace period**; it is an **explicit, itemized, task-by-task disposition process administered personally by the Quality Manager**.
  - All historical submissions authored by the outgoing officer remain **forensically immutable** (author IDs are never rewritten).
- **Multi-Step Replacement & Handover Flow:**

```mermaid
flowchart TD
    Step1["Step 1: Selection\n• Select Organizational Unit\n• Display Outgoing Officer & Active Work Summary\n• Search & Select Replacement Candidate"]
    --> Step2["Step 2: Task-by-Task Disposition\n• Table of Outgoing Officer's In-Flight Drafts\n• Table of Open CAR Corrective Action Replies\n• QM assigns disposition & recipient for each item"]
    --> Step3["Step 3: Justification & Reason\n• Enter Mandatory Institutional Justification Text\n• Confirm Legal/Policy Reference"]
    --> Step4["Step 4: Summary Review & Confirmation\n• Complete Handover Audit Summary\n• Immediate Server-Side Write Access Revocation Checkbox\n• Confirm & Commit Transaction"]
    --> Step5["Step 5: Historical Audit Record\n• Handover logged to quality_officer_appointments\n• Immutable audit trail entry generated"]
```

- **Detailed Step Specification:**
  - **Step 1 (Unit & Officer Selection):**
    - Target Unit: Read-only name and code (e.g., `Faculty of Information Technology`).
    - Outgoing Officer Card: Name, Staff ID, Appointment Date, Total Active Audits.
    - Replacement Candidate Selector: Virtualized combobox searching university staff directory.
  - **Step 2 (Itemized Open Task Handover Table):**
    - Displays every active in-flight task owned by the outgoing officer:
      - *Draft Evidence Uploads:* Draft document code, target clause, last edited date. Disposition Options:
        1. `Reassign to New Officer` (Default)
        2. `Archive / Cancel Incomplete Draft`
        3. `Retain Under Department Head Supervision`
      - *Open Corrective Action Responses (CARs):* Finding ID, clause, response deadline. Disposition Options:
        1. `Reassign to New Officer` (Default)
        2. `Assign to Faculty Dean / Unit Head`
    - Per-Task Notes: Optional disposition rationale per item.
  - **Step 3 (Mandatory Institutional Justification):**
    - Textarea: "السبب الإداري الإلزامي للاستبدال وتدوير المهام" ("Mandatory Institutional Justification for Replacement"). Minimum 15 characters.
  - **Step 4 (Summary Review & Security Commitment):**
    - Full summary showing: Outgoing officer name, Incoming officer name, Count of tasks reassigned to new officer, Count of tasks archived, Count of tasks escalated.
    - Acknowledgment Checkbox: "أقر بصفتي مديراً لعمادة الجودة بصحة قرار التعيين وسحب صلاحيات التعديل السابقة فورياً."
- **Primary Action:** "اعتماد التعيين ونقل المهام المحددة" ("Confirm Appointment & Execute Handover").
- **Backend Dependencies:** `GET /api/v1/organization/units/:id/open-tasks`, `POST /api/v1/organization/units/:id/officers` (Accepts candidate ID, justification, and explicit task disposition map).

---

### Screen 8: Organizational Unit Hierarchy Browser (`/governance/units`)
- **Purpose & Intended Roles:** Visualizes Zarqa University's institutional tree (Presidency → Deanships/Faculties → Academic Departments / Administrative Directorates / Specialized Centers).
- **Information Hierarchy:**
  1. Header: Hierarchy tree summary, unit search filter.
  2. Interactive Tree-Grid / Nested Accordion:
     - Level 1: Presidency & Quality Deanship.
     - Level 2: Faculties (IT, Nursing, Pharmacy, Arts, etc.) & Directorates (HR, Admissions, IT Center).
     - Level 3: Academic Departments (Computer Science, Software Engineering).
     - Per Unit Row: Unit Name (Arabic & English), Unit Code, Unit Head / Dean, Assigned Quality Officer, Active ISO Audits Badge.
- **Primary Action:** Click unit to view unit profile, historical audits, and assigned documents.
- **Backend Dependencies:** `GET /api/v1/organization/hierarchy`.

---

### Screen 9: ISO Requirements & Clause Browser (`/standards`)
- **Purpose & Intended Roles:** Master reference catalog for international standards (ISO 9001:2015, and ISO 21001:2018 [Flagged: edition/scope requires verification against official university requirements]).
- **Information Hierarchy:**
  1. Standard Switcher Tabs: `ISO 9001:2015` | `ISO 21001:2018 (قيد التحقق المؤسسي)`.
  2. Search Box: Clause number or keyword search (e.g., "سياق المنظمة", "8.5.1", "القيادة").
  3. Clause Tree Browser:
     - Main Clause (e.g., `البند 4: سياق المنظمة`).
     - Sub-Clauses (e.g., `4.1 فهم المنظمة وسياقها`, `4.2 فهم احتياجات وتوقعات الأطراف المعنية`).
     - Requirement Details Panel: Official text in Arabic and English, mandatory vs optional guidance, recommended institutional evidence types (Syllabi, Minutes, Surveys).
- **Primary Action:** Expand/collapse clauses, copy clause reference code.
- **Backend Dependencies:** `GET /api/v1/standards`, `GET /api/v1/standards/:id/clauses`.

---

### Screen 10: Audit Findings & Corrective Actions (CARs) Hub (`/findings`)
- **Purpose & Intended Roles:** Management of Non-Conformances (CARs), Observations, and Opportunities for Improvement. Accessible to all roles scoped by unit or assignment.
- **Information Hierarchy:**
  1. Header: Total findings count, Severity breakdown pills (`Major Non-Conformance: 2`, `Minor Non-Conformance: 5`, `Observation: 8`).
  2. Filter Bar: Status (`Open`, `Response Submitted`, `Verified & Closed`), Severity, Target Unit, Due Date window.
  3. Findings Data Cards / Table:
     - Finding ID (`CAR-2026-IT-001`), Linked Audit, Clause Reference, Severity Badge, Description Excerpt, Due Date, Response Status.
  4. Finding Detail / Response Slide-Over Drawer:
     - Auditor's Finding Description & Evidence citation.
     - Quality Officer's Corrective Action Response (Root cause analysis, corrective action plan, attached revision evidence).
     - Lead Auditor's Verification & Closure Decision.
- **Primary Action:** "تقديم خطة الإجراء التصحيحي" ("Submit Corrective Action Plan") (Quality Officer) / "اعتماد إغلاق الملاحظة بعد التحقق" ("Verify & Close Specific Finding") (Lead Auditor / QM).  
  *Note on Scope:* Closing an individual finding (CAR closure) resolves a specific deficiency and is strictly distinct from closing an audit engagement (`ReadyForClosure → Closed`), which is exclusively authorized for the Quality Manager.
- **Backend Dependencies:** `GET /api/v1/findings`, `POST /api/v1/findings/:id/responses`, `POST /api/v1/findings/:id/close`.

---

### Screen 11: Compliance Reports & Institutional Summaries (`/reports`)
- **Purpose & Intended Roles:** High-level analytics and compliance scorecards for the University Presidency, Quality Manager, and Deans.
- **Information Hierarchy:**
  1. Header: Report Cycle Selector (Academic Year 2025/2026), Export Menu (PDF, Excel).
  2. Institutional Compliance Scorecard:
     - Overall University ISO Conformity Percentage gauge.
     - College-by-College Compliance Comparison Bar Chart.
     - Top Recurring Non-Conformances by ISO Clause chart.
     - On-Time Finding Resolution Rate metric card.
  3. Detailed Summary Table: Units, Audit Status, Total Clauses Assessed, Compliant, Minor Non-Conformances, Major Non-Conformances.
- **Primary Action:** "تصدير التقرير الرسمي لعمادة الجودة (PDF)" ("Export Official Deanship Audit Report - PDF").
- **Backend Dependencies:** `GET /api/v1/reports/compliance-summary`, `GET /api/v1/reports/export/pdf`.

---

### Screen 12: User Profile, Preferences & Notification Settings (`/profile`)
- **Purpose & Intended Roles:** Manages personal preferences, contact verification, active session tokens, and notification subscriptions.
- **Information Hierarchy:**
  1. User Card: Full name (Arabic/English), Staff ID, Email, Assigned Roles & Scopes.
  2. Language & Regional Settings:
     - Preferred Interface Language: `[العربية (افتراضي)]` / `[English]`.
     - Calendar Format: `Gregorian (ميلادي)` / `Hijri (هجري)`.
     - Number Format: `Western (1, 2, 3)` / `Eastern Arabic (١، ٢، ٣)`.
  3. Notification Preferences: Checkbox matrix for Email vs In-App alerts.
  4. Active Sessions List: Device, IP address, last active timestamp, "تسجيل الخروج من كافة الأجهزة" ("Sign Out from All Devices").
- **Primary Action:** "حفظ التفضيلات" ("Save Preferences").
- **Backend Dependencies:** `GET /api/v1/users/me`, `PUT /api/v1/users/me/preferences`.

---

### Screen 13: Universal System States & Error Framework
- **13.1. Loading State (Skeleton):**
  - Content-aware skeleton blocks with subtle shimmer animation (`#F1F5F9` to `#E2E8F0`).
  - Skeleton screens match the exact geometry of target tables, cards, and split-panes to eliminate layout shift (CLS = 0).
- **13.2. Empty State:**
  - Contextual illustration, clear descriptive headline (e.g., "لا توجد أدلة مرفوعة لهذا البند حتى الآن"), helpful guidance sentence, and primary call-to-action button (e.g., "رفع أول دليل إثبات").
- **13.3. Technical Error State (RFC 7807 Alert):**
  - Alert banner with red border (`#FECACA`), crimson headline, detailed error explanation, unique `Trace-ID` in monospace LTR, and a "محاولة مجدداً" ("Retry") button.
- **13.4. Access Denied State (403 Forbidden):**
  - Centered shield icon, headline: "عفواً، لا تملك الصلاحية للوصول إلى هذا القسم" ("Access Denied: Insufficient Role Permissions").
  - Explanation: Displays required role (e.g., "هذه الصفحة مخصصة لمدير الجودة فقط") and a button to return to `/dashboard`.
- **13.5. Destructive Action Confirmation Dialog:**
  - Two-step confirmation modal with red warning icon for actions like cancelling an audit or replacing a Quality Officer. Requires explicit confirmation text input or verification checkbox before enabling the confirm button.
