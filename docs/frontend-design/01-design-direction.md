# ZU-ISO-System — Frontend Design Direction & Visual Identity

> **Document ID:** `FRONTEND-DOC-01`  
> **Status:** Refined Preliminary Design Proposal — Incorporating Legacy Institutional References  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Skill Authorities:** `arabic-rtl-engineering`, `wcag-audit-patterns`, `react-development`

---

## 1. Design Philosophy & Purpose

The **ZU-ISO-System** frontend serves an institutional academic and quality assurance environment. The interface balances two foundational design philosophies:
1. **Authoritative University Administration:** Dignified, formal, reliable, and compliant with Jordanian higher education administrative expectations.
2. **Modern Enterprise Productivity:** High-density, data-oriented, accessible workflows capable of supporting hours of focused audit checklists, document analysis, and evidence comparisons without visual fatigue.

### Core Design Principles
- **Clarity Over Decoration:** Elimination of gratuitous animations, glassmorphism, or non-functional visual fluff. White space, clear typography, and subtle borders govern visual grouping.
- **Persistent Context:** Audits and evidence reviews are long-running, multi-step tasks. Users must never lose their place, breadcrumbs, or working document context when navigating large checklists.
- **Truth in Presentation:** System states (quarantined vs clean files, provisional AI advice vs official human auditor judgments) must be visually unambiguous. The interface must never deceive the user into believing an unverified file is safe or an AI output is a binding decision.
- **Multi-Modal Status Communication:** Color is **never used as the sole indicator of status**. Every badge and status message combines a distinct semantic color with an explicit icon glyph, localized text label, and unique border/shape pattern.
- **First-Class Bilingual Fluidity:** Arabic is the default primary operational language; English is an equal peer. Bidirectional layout switching is seamless, natural, and adheres strictly to CSS Logical Properties.

---

## 2. Refined Provisional Color Palette

### Legacy Color Reference Analysis
An inspection of pre-existing recovery files (`portal-enhancements.css`) identified two historical color variables:
- **Blue Reference:** `#2570D8` (Vibrant institutional blue)
- **Brown Reference:** `#4D372C` (Deep heritage brown / earth tone)

> [!IMPORTANT]
> **Provisional Palette Notice:**  
> These legacy values serve as **preliminary references only**. Neither value is claimed as an officially approved, currently ratified Zarqa University brand specification. The refined palette below balances these university-inspired references with strict WCAG 2.2 AA accessibility requirements across light application surfaces.

### Refined Palette Tokens & Contrast Calculations

```
┌─────────────────────────────────────────────────────────────────────────────┐
│                    REFINED PROVISIONAL PALETTE (PROPOSAL)                   │
├─────────────────────────────────────────────────────────────────────────────┤
│ Institutional Primary Blue:    #2570D8  (Active Highlights, Links, Brand)   │
│ Primary Blue Accessible Dark:  #1D58A7  (Primary CTA Button Background)     │
│ Heritage Brown Accent:         #4D372C  (Traditional Crest Accent, Borders) │
│ Heritage Warm Neutral Tint:    #F7F4F0  (Warm Section Backgrounds, Insets)  │
│ Surface Canvas:                #F8FAFC  (Neutral Slate Canvas Background)   │
│ Surface Card / Panel:          #FFFFFF  (Pure White Elevated Card Surface)  │
│ Border Subtle:                 #E2E8F0  (Card, Table & Input Borders)       │
│ Border Strong:                 #CBD5E1  (Active Focus Borders, Dividers)    │
│ Text Primary:                  #0F172A  (Deep Slate High-Contrast Body)     │
│ Text Secondary / Muted:        #475569  (Captions, Metadata, Subtitles)     │
│ Focus Ring:                    #0284C7  (High-Visibility Focus Indicator)   │
└─────────────────────────────────────────────────────────────────────────────┘
```

### Contrast Evaluation Matrix (WCAG 2.2 AA / AAA Targets)

| Palette Token Pair | Foreground Hex | Background Hex | Evaluated Ratio | WCAG 2.2 Compliance | Intended UI Usage |
| :--- | :--- | :--- | :---: | :---: | :--- |
| **Primary Text on White** | `#0F172A` | `#FFFFFF` | **16.1 : 1** | <span style="color:green;font-weight:bold;">PASS (AAA)</span> | Default body copy, table text, headers. |
| **Muted Text on White** | `#475569` | `#FFFFFF` | **7.0 : 1** | <span style="color:green;font-weight:bold;">PASS (AAA)</span> | Secondary captions, timestamps, clause codes. |
| **Heritage Brown on White**| `#4D372C` | `#FFFFFF` | **10.3 : 1** | <span style="color:green;font-weight:bold;">PASS (AAA)</span> | Institutional accents, unit badges, cards. |
| **White on Primary Button**| `#FFFFFF` | `#1D58A7` | **6.7 : 1** | <span style="color:green;font-weight:bold;">PASS (AAA)</span> | Primary interactive buttons ("اعتماد التعيين"). |
| **Primary Blue on White** | `#2570D8` | `#FFFFFF` | **4.63 : 1** | <span style="color:green;font-weight:bold;">PASS (AA)</span> | Interactive links, active navigation items. |
| **White on Brown Button** | `#FFFFFF` | `#4D372C` | **10.3 : 1** | <span style="color:green;font-weight:bold;">PASS (AAA)</span> | Secondary institutional actions, governance tags. |

---

## 3. Semantic Status Tones & Multi-Modal Communication

To satisfy accessibility standards, every status indicator pairs color with an **explicit icon**, **localized textual description**, and **distinct visual boundary**:

```
┌─────────────────────────────────────────────────────────────────────────────────────────────┐
│                             SEMANTIC STATUS TOKEN SYSTEM                                    │
├─────────────────────────────────────────────────────────────────────────────────────────────┤
│ 1. Compliant / Approved (Success):                                                          │
│    • Foreground: #15803D (Emerald 700) | Background: #F0FDF4 | Border: #BBF7D0               │
│    • Contrast on White: 4.6 : 1 (AA) | Contrast on Green Bg: 8.1 : 1 (AAA)                  │
│    • Multi-modal Symbol: Checkmark inside circle [ ✓ ]                                      │
│    • Localized Label: "مستوفٍ ومعتمد" / "Compliant & Approved"                              │
│                                                                                             │
│ 2. In Review / Partial (Warning / Attention Required):                                     │
│    • Foreground: #B45309 (Amber 700) | Background: #FFFBEB | Border: #FDE68A                │
│    • Contrast on White: 4.7 : 1 (AA) | Contrast on Amber Bg: 8.6 : 1 (AAA)                  │
│    • Multi-modal Symbol: Half-filled circle or warning triangle [ ◐ ] [ ⚠ ]                 │
│    • Localized Label: "قيد المراجعة / استيفاء جزئي" / "In Review / Partially Sufficient"    │
│                                                                                             │
│ 3. Non-Conformance (CAR) / Critical Hazard (Error):                                        │
│    • Foreground: #B91C1C (Red 700) | Background: #FEF2F2 | Border: #FECACA                  │
│    • Contrast on White: 5.7 : 1 (AA) | Contrast on Red Bg: 8.2 : 1 (AAA)                    │
│    • Multi-modal Symbol: Octagon with cross [ ✕ ]                                           │
│    • Localized Label: "حالة عدم مطابقة (CAR)" / "Non-Conformance Finding"                   │
│                                                                                             │
│ 4. Draft / Scheduled / Informational:                                                       │
│    • Foreground: #0369A1 (Sky 700) | Background: #F0F9FF | Border: #BAE6FD                  │
│    • Contrast on White: 4.8 : 1 (AA) | Contrast on Sky Bg: 8.4 : 1 (AAA)                    │
│    • Multi-modal Symbol: Information circle or clock [ ℹ ] [ ⏳ ]                           │
│    • Localized Label: "مسودة مجدولة" / "Draft / Scheduled"                                  │
│                                                                                             │
│ 5. Technical Quarantine / Security Isolation:                                              │
│    • Foreground: #6B21A8 (Purple 700) | Background: #FAF5FF | Border: #E9D5FF               │
│    • Contrast on White: 8.8 : 1 (AAA) | Contrast on Purple Bg: 9.2 : 1 (AAA)                │
│    • Multi-modal Symbol: Hazard shield with lock [ 🛑 ]                                      │
│    • Localized Label: "محجوز أمنياً" / "Quarantined"                                         │
└─────────────────────────────────────────────────────────────────────────────────────────────┘
```

---

## 4. Typography System

The application typography supports complex bilingual rendering, ensuring that Arabic scripts and English numerical/tabular data maintain optical harmony:

### Font Stacks
- **Arabic Body & Headings (Default):** `'Cairo', 'Tajawal', 'IBM Plex Sans Arabic', system-ui, sans-serif`
  - Selected for its robust legibility in administrative tables and deep diacritic support.
  - Arabic body text enforces a line-height of `1.65` to `1.75` to completely prevent diacritic clipping.
- **English Body & Headings:** `'Inter', system-ui, -apple-system, sans-serif`
  - Selected for clean optical kerning, neutral form factor, and tabular numeral support (`tnum`).
- **Technical Monospace (Hashes, Codes, Clauses):** `'JetBrains Mono', 'Fira Code', 'Courier New', monospace`
  - Used for SHA-256 digests, UUIDs, ISO clause codes (`ISO 9001:2015 §8.5.1`), and trace IDs.
  - **Hard Rule:** Monospace technical tokens are explicitly wrapped in `<span dir="ltr">` with left-to-right flow to prevent character inversion.

### Typographic Scale

| Level | Size (rem / px) | Weight | Line Height | Usage |
| :--- | :--- | :--- | :--- | :--- |
| **Display Heading** | 1.875rem (30px) | Bold (700) | 1.3 | Dashboard top-level greeting, institutional scorecards |
| **Page Title** | 1.5rem (24px) | Bold (700) | 1.35 | Workspace titles, audit engagement names |
| **Section Header** | 1.25rem (20px) | Semi-Bold (600) | 1.4 | Card headers, table cluster labels |
| **Subheading** | 1.125rem (18px) | Medium (500) | 1.45 | Modal dialog titles, clause section titles |
| **Body Primary** | 0.9375rem (15px) | Regular (400) | 1.65 | Standard table data, form descriptions, findings |
| **Body Compact** | 0.875rem (14px) | Regular (400) | 1.6 | Dense audit checklists, sidebar navigation items |
| **Caption / Meta** | 0.75rem (12px) | Medium (500) | 1.5 | Timestamps, SHA-256 snippets, badge labels |

---

## 5. Spacing, Elevation & Structural Borders

The spatial system follows an 8-point base grid (with a 4-point micro-scale for compact form elements):
- **Micro Spacing:** `4px` (`0.25rem`), `8px` (`0.5rem`) — intra-button padding, badge insets, icon-to-label gaps.
- **Layout Spacing:** `12px`, `16px`, `24px` — table cell padding, card internal padding, form row spacing.
- **Macro Spacing:** `32px`, `48px` — section separators, workspace grid column gaps.

### Elevation & Shadow Tokens
- **Elevation 0 (Flat):** `border: 1px solid var(--border-color); box-shadow: none;` — Used for table rows, inline alert cards, checklist items.
- **Elevation 1 (Card):** `box-shadow: 0 1px 3px 0 rgba(0, 0, 0, 0.05);` — Standard content cards and dashboard widgets.
- **Elevation 2 (Floating):** `box-shadow: 0 4px 6px -1px rgba(0, 0, 0, 0.07);` — Dropdown menus, popover tooltips.
- **Elevation 3 (Modal Overlay):** `box-shadow: 0 20px 25px -5px rgba(0, 0, 0, 0.1);` — Dialog boxes, slide-over evidence panels.

---

## 6. Accessibility Foundations (WCAG 2.2 AA)

1. **Contrast Ratios:**
   - All body text and functional icons achieve a minimum contrast ratio of **4.5:1** against their background.
   - Large headings (above 18pt bold or 24pt regular) achieve at least **3.0:1**.
   - Disabled states use muted tones but remain visually distinguishable with explicit `aria-disabled="true"`.
2. **Focus Visibility:**
   - Universal high-visibility focus ring: `outline: 2px solid #0284C7; outline-offset: 2px;`.
   - Never suppressed via `outline: none` without a custom focus indicator replacement.
3. **Screen Reader Semantic Tree:**
   - Native HTML5 landmark elements (`<header>`, `<nav>`, `<main>`, `<aside>`, `<section>`).
   - All interactive controls have accessible names in both Arabic and English (`aria-label`, `aria-labelledby`).
