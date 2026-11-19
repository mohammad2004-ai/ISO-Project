# ZU-ISO-System — Component Inventory & Design Tokens

> **Document ID:** `FRONTEND-DOC-06`  
> **Status:** Refined Preliminary Design Baseline — Pending User Review & Confirmation  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Skill Authorities:** `react-development`, `typescript-pro`, `arabic-rtl-engineering`, `wcag-audit-patterns`

---

## 1. Component Architecture & Design Tokens

The ZU-ISO-System component system is built on **Radix UI Primitives** and styled via **Tailwind CSS** using custom semantic tokens. All components are headless-accessible, strictly typed with TypeScript, and inherently bidirectional.

### 1.1. Refined Design Tokens (CSS Variables)

```css
:root {
  /* Institutional Brand Tokens (Provisional Proposal) */
  --zu-primary: #2570d8;          /* Primary University Blue */
  --zu-primary-dark: #1d58a7;     /* Accessible Dark Blue for Buttons */
  --zu-accent: #4d372c;           /* Heritage Brown / Earth Accent */
  --zu-accent-tint: #f7f4f0;      /* Warm Neutral Surface Tint */
  --zu-success: #15803d;          /* ISO Compliance Emerald */

  /* Surface & Canvas */
  --bg-canvas: #f8fafc;           /* Neutral Slate Canvas */
  --bg-surface: #ffffff;          /* Pure White Card Surface */
  --border-subtle: #e2e8f0;       /* Card & Input Outlines */
  --border-strong: #cbd5e1;       /* Active Focus Borders & Dividers */

  /* Typography */
  --text-main: #0f172a;           /* Deep Slate High-Contrast Body */
  --text-muted: #475569;          /* Muted Secondary Text */
  --text-subtle: #94a3b8;         /* Inactive / Placeholder Text */

  /* Focus & Radii */
  --ring-focus: #0284c7;          /* High-Visibility Focus Ring */
  --radius-sm: 4px;
  --radius-md: 8px;
  --radius-lg: 12px;
}
```

---

## 2. Interactive Component Inventory

### 2.1. Button System (`<Button />`)
- **Variants:**
  - `Primary`: Solid Dark Blue background (`--zu-primary-dark: #1D58A7`), white text (Contrast 6.7:1 AAA). Used for main workflow actions ("تسجيل الدخول", "اعتماد التعيين", "حفظ التقييم").
  - `Secondary / Outline`: Slate border (`--border-strong`), subtle background on hover. Used for auxiliary actions ("تصدير", "إلغاء", "إعادة ضبط").
  - `Heritage Accent`: Heritage Brown background (`--zu-accent: #4D372C`), white text (Contrast 10.3:1 AAA). Used for governance actions and unit management.
  - `Destructive`: Solid Crimson Red (`#B91C1C`), white text. Used for irreversible or high-risk actions ("إلغاء التدقيق", "حذف المسودة").
  - `Ghost`: Transparent background, highlights on hover. Used for table row action menus and icon buttons.
- **States:** Default, Hover, Active, Focus-Visible (2px outline), Disabled (`opacity-50 pointer-events-none aria-disabled="true"`), Loading (replaces leading icon with an accessible spinning ring, text remains visible with `aria-busy="true"`).

### 2.2. Split-Pane Divider Component (`<SplitPaneDivider />`)
- **Purpose:** Manages the draggable and keyboard-accessible divider between the clause checklist and the document viewer.
- **Architecture:**
  - 6px wide vertical strip (`w-1.5`) with hover/focus expansion (`w-2.5`).
  - Rendered with `role="separator"`, `aria-orientation="vertical"`, `aria-valuenow="45"`, `aria-valuemin="25"`, `aria-valuemax="75"`.
  - Mouse/touch drag listener clamps widths between minimum bounds:
    - Minimum Checklist Width: `320px`.
    - Minimum Document Viewer Width: `420px`.
  - Keyboard Support: Focused divider responds to `ArrowLeft` / `ArrowRight` (moves 5%), `Home` (resets to 45/55).

### 2.3. Task Handover Matrix Table (`<TaskHandoverTable />`)
- **Purpose:** Used inside the Quality Officer replacement modal to allow the Quality Manager to decide the individual disposition of each in-flight draft and CAR reply.
- **Columns:**
  1. Task Identifier / Target ISO Clause (Monospace LTR).
  2. Item Description & Current Stage (e.g., Draft upload vs Open CAR response).
  3. Last Activity & Due Date.
  4. Disposition Action Dropdown (`Reassign to New Officer`, `Archive Draft`, `Escalate to Dean`).
  5. Disposition Rationale / Notes (Input).

### 2.4. Technical File Validation Status Badge (`<ValidationStatusBadge />`)
Renders the automated technical health status of an uploaded evidence file:
- **`PendingValidation`:** Sky Blue badge with pulsing clock icon: `[ ⏳ قيد الفحص الفني ]`.
- **`PassedValidation`:** Emerald Green badge with shield-check icon: `[ 🛡 سليم ومتحقق منه ]`.
- **`FailedValidation`:** Amber badge with cross icon: `[ ✕ فشل التحقق الفني ]`.
- **`Quarantined`:** Purple badge with hazard shield icon: `[ 🛑 محجوز أمنياً ]`.

### 2.5. AI Advisory Card (`<AIAdvisoryCard />`)

> [!IMPORTANT]
> **Mandatory AI Advisory UX Specifications:**  
> The AI advisory component is designed as a **collapsible, distinctive advisory card** clearly demarcated from official human audit records.

```
┌─────────────────────────────────────────────────────────────────────────────┐
│ 🤖 توصية استشارية من الذكاء الاصطناعي — لا تمثل قرار امتثال نهائيًا.        │
│    AI Advisory — Not a Final Compliance Decision.                   [▲ طي]  │
├─────────────────────────────────────────────────────────────────────────────┤
│ Target Clause: ISO 9001:2015 §8.5.1 Control of Service Provision            │
│ Advisory Match Score: 86% | Confidence: High | Processed locally on-premise │
├─────────────────────────────────────────────────────────────────────────────┤
│ Key Matched Excerpts:                                                       │
│ • Page 2, Paragraph 3: "تلتزم الكلية بمراجعة خطط المساقات الدراسية سنويًا..."  │
│ • Page 4: Formal approval signature block identified.                       │
│                                                                             │
│ Potential Gaps Identified by Model:                                         │
│ ⚠ The annual review date appears dated 2024; verify if updated 2026 version │
│   was submitted.                                                            │
│                                                                             │
│ Model Limitations & Uncertainty Note:                                      │
│ ℹ Document contains handwritten signatures; visual auditor verification of  │
│   Dean's signature is recommended.                                          │
├─────────────────────────────────────────────────────────────────────────────┤
│ Notice: This advisory analysis was generated by local machine intelligence  │
│ to assist the auditor. Final compliance determination and audit closure     │
│ require independent human auditor evaluation and signature.                 │
└─────────────────────────────────────────────────────────────────────────────┘
```

#### Behavioral Rules:
1. **Mandatory Dual-Language Banner:** Displays the exact mandated disclaimer:
   - Arabic: *"توصية استشارية من الذكاء الاصطناعي — لا تمثل قرار امتثال نهائيًا."*
   - English: *"AI Advisory — Not a Final Compliance Decision."*
2. **Expand / Collapse Mechanism:**
   - Clicking the card header or the `[▲ طي]` / `[▼ توسيع]` button toggles the body with a smooth accordion transition.
   - Expanded/collapsed state is stored in session state per user.
3. **Visual Separation:** Framed in a distinct dashed border (`border: 1px dashed #6366F1; background: #F8FAFC;`) to prevent confusion with official auditor findings.
4. **No Independent Decision Controls:** Contains **zero buttons** to approve compliance, close an audit, or alter official scores. It serves solely as an analytical reading aid for the human auditor.
5. **Mock Data Labeling:** During development and prototype reviews, all simulated advisory scores are explicitly stamped with a `[MOCK DATA — ADVISORY ONLY]` badge.
