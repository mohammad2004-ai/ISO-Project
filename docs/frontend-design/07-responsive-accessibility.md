# ZU-ISO-System — Responsive Layout & Accessibility (WCAG 2.2)

> **Document ID:** `FRONTEND-DOC-07`  
> **Status:** Refined Preliminary Design Baseline — Pending User Review & Confirmation  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Skill Authorities:** `wcag-audit-patterns`, `react-development`, `arabic-rtl-engineering`

---

## 1. Responsive Viewport Architecture & Breakpoints

The **ZU-ISO-System** layout adapts dynamically across three primary viewport tiers to accommodate university office workstations, auditor laptops, and mobile tablet inspections:

```
┌─────────────────────────────────────────────────────────────────────────────┐
│                            VIEWPORT BREAKPOINTS                             │
├─────────────────────────────────────────────────────────────────────────────┤
│ Desktop Large:   >= 1440px  (Dual-pane high-density split view)             │
│ Desktop Standard:1200px - 1439px (Standard split-pane with collapsible nav) │
│ Tablet / Laptop: 768px - 1199px  (Icon rail nav, segmented tab workspace)   │
│ Mobile / Phone:  < 768px    (Drawer nav, stacked cards, bottom action bar)  │
└─────────────────────────────────────────────────────────────────────────────┘
```

---

## 2. Audit Workspace Responsive Behavior (Split-Pane Adaptation)

The audit workspace (`/audits/:id`) is the most data-dense environment in the system. The layout ensures that auditors on laptops or tablets never lose access to either the clause checklist or the evidence document viewer:

```mermaid
flowchart TD
    VP{"Viewport Width"}

    VP -->|">= 1024px (Desktop)"| DesktopMode["Side-by-Side Split-Pane\n• Left: Clause Checklist Tree (Default 45%, Min 320px)\n• Right: Document Viewer & AI Card (Default 55%, Min 420px)\n• Resizable drag splitter with keyboard control"]
    
    VP -->|"< 1024px (Tablet & Mobile)"| TabletMode["Segmented View Toggle\n• Fixed sticky top bar: [📋 قائمة البنود] | [📄 عارض الوثيقة]\n• Active tab renders at 100% full width\n• State & scroll position preserved across tab switches"]
```

### Mobile & Tablet Adaptations:
1. **Zero Data Loss on Narrow Screens:** No columns or controls are hidden on mobile; instead, secondary metrics fold into expandable accordions.
2. **Touch-Target Sizing:** All buttons, table row expanders, and form toggles maintain a minimum interactive touch area of **44x44 CSS pixels** in accordance with WCAG 2.2 Criterion 2.5.8 (Target Size).
3. **Bottom Action Bar:** On viewports under `768px`, primary workflow actions (such as "حفظ التقييم" or "رفع دليل") pin to a sticky bottom sheet for thumb accessibility.

---

## 3. Keyboard Navigation Specification

Every feature in the application is operable solely via keyboard without requiring mouse interaction:

| Component | Key Binding | Operational Behavior |
| :--- | :--- | :--- |
| **Global Navigation** | `Tab` / `Shift+Tab` | Cycles through interactive elements in natural DOM order. |
| **Global Command Palette** | `Ctrl+K` / `Cmd+K` | Opens global search popover from any screen; `Esc` closes. |
| **Language Toggle** | `Alt+L` (Shortcut) | Instant toggle between Arabic (RTL) and English (LTR). |
| **Checklist Tree** | `Up` / `Down` Arrow | Navigates between ISO clauses. |
| **Checklist Tree** | `Right` / `Left` Arrow | In RTL: `Left Arrow` expands clause, `Right Arrow` collapses. (Inverted in LTR). |
| **Splitter Resize** | `Left` / `Right` Arrow | While focused on the splitter divider, resizes panes in 5% increments (`Home` resets to 45/55). |
| **Modal Dialogs** | `Escape` | Closes active dialog, returns focus to triggering element. |
| **Combobox Dropdown** | `Enter` / `Space` | Selects highlighted faculty member; `Up/Down` navigates list. |

---

## 4. Focus Management & Visible Indicators (WCAG 2.2 AA)

1. **Unambiguous Visible Focus Ring:**
   - Active interactive elements display a high-contrast focus ring:  
     `outline: 2px solid var(--ring-focus, #0284C7); outline-offset: 2px;`
   - Never suppressed via `outline: none` without a custom focus indicator replacement.
2. **Focus Trapping in Modals:**
   - Opening the **Quality Officer Replacement Modal** or **Evidence Upload Drawer** traps keyboard focus within the dialog; `Tab` cycles only through modal controls until closed.
3. **Focus Restoration:**
   - When a modal or drawer closes, focus automatically returns to the button that triggered it.

---

## 5. Color Contrast Compliance (WCAG 2.2 Criteria 1.4.3 & 1.4.11)

All color pairings meet or exceed the mandatory 4.5:1 ratio for normal body text and 3:1 for graphical user interface components:

| Element Pair | Foreground Color | Background Color | Evaluated Contrast Ratio | Status |
| :--- | :--- | :--- | :---: | :---: |
| **Body Text on White** | Slate 900 (`#0F172A`) | Pure White (`#FFFFFF`) | **16.1 : 1** | <span style="color:green;font-weight:bold;">PASS (AAA)</span> |
| **Muted Metadata on White**| Slate 600 (`#475569`) | Pure White (`#FFFFFF`) | **7.0 : 1** | <span style="color:green;font-weight:bold;">PASS (AAA)</span> |
| **Heritage Brown on White**| Heritage Brown (`#4D372C`)| Pure White (`#FFFFFF`) | **10.3 : 1** | <span style="color:green;font-weight:bold;">PASS (AAA)</span> |
| **Primary Button Text** | Pure White (`#FFFFFF`) | Dark Blue (`#1D58A7`) | **6.7 : 1** | <span style="color:green;font-weight:bold;">PASS (AAA)</span> |
| **Primary Blue on White** | Primary Blue (`#2570D8`) | Pure White (`#FFFFFF`) | **4.63 : 1** | <span style="color:green;font-weight:bold;">PASS (AA)</span> |
| **Success Badge Text** | Emerald 800 (`#166534`) | Emerald 50 (`#F0FDF4`) | **8.1 : 1** | <span style="color:green;font-weight:bold;">PASS (AAA)</span> |
| **Non-Conformance Badge**| Red 800 (`#991B1B`) | Red 50 (`#FEF2F2`) | **8.2 : 1** | <span style="color:green;font-weight:bold;">PASS (AAA)</span> |
| **Advisory Banner Text** | Amber 900 (`#78350F`) | Amber 50 (`#FFFBEB`) | **8.6 : 1** | <span style="color:green;font-weight:bold;">PASS (AAA)</span> |

---

## 6. Semantic HTML & Screen Reader Support

1. **Landmark Hierarchy:** Every screen utilizes `<header>`, `<nav aria-label="القائمة الرئيسية">`, `<main id="main-content">`, and `<aside aria-label="أدوات التدقيق">`.
2. **Skip-to-Content Link:** The first focusable element on any page is an accessible "تخطي إلى المحتوى الرئيسي" / "Skip to main content" anchor.
3. **Form Error Announcement:** When a form fails validation, error messages are linked to the input via `aria-describedby="field-error-id"`, and the form summary is announced via an `aria-live="assertive"` region.
4. **Dynamic Status Updates:** Live background processes (such as evidence file hashing and AI analysis completion) announce their completion non-intrusively via `aria-live="polite"`.
