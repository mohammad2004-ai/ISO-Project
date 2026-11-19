# ZU-ISO-System — Bilingual Engineering & RTL/LTR Specification

> **Document ID:** `FRONTEND-DOC-05`  
> **Status:** Preliminary Design Baseline — Pending User Review & Confirmation  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Skill Authorities:** `arabic-rtl-engineering`, `wcag-audit-patterns`, `react-development`

---

## 1. Core Bilingual Principles

The **ZU-ISO-System** is engineered as a natively bilingual platform reflecting the official administrative and academic environment of Zarqa University in the Hashemite Kingdom of Jordan:

- **Primary Baseline Language:** **Arabic (`ar`)** is the primary operational default for all screens, navigation, and system notifications.
- **Default Document Direction:** **Right-to-Left (`dir="rtl"`)**.
- **Secondary Peer Language:** **English (`en`)** is fully supported as an equal peer in **Left-to-Right (`dir="ltr"`)**.
- **Zero Redundant Stylesheets:** The entire application uses a single unified CSS architecture governed by **CSS Logical Properties**. Layouts flip automatically based on the document-level `dir` attribute without duplicate stylesheets or physical override hacks.

---

## 2. Document-Level Direction & Language Synchronization

Language switching is managed at the root HTML element through an accessible synchronization effect:

```mermaid
flowchart LR
    UserToggle["User Clicks Language Switcher\n(Header: '🌐 English' / '🌐 العربية')"]
    Store["Client Locale Store\n(localStorage + React Context)"]
    DocRoot["HTML Root Element (<html dir='...' lang='...'>)"]
    ComponentTree["React Component Tree\n(Re-renders with localized strings & logical flow)"]

    UserToggle --> Store
    Store --> DocRoot
    Store --> ComponentTree
```

### HTML Root Attributes:
- **Arabic Mode (Default):**
  `<html lang="ar" dir="rtl" class="font-arabic">`
- **English Mode:**
  `<html lang="en" dir="ltr" class="font-english">`

---

## 3. Mandatory CSS Logical Properties Standards

Physical directional properties (`left`, `right`) are strictly forbidden across all layout containers, grids, flexboxes, and margins. Developers and components must exclusively use **CSS Logical Properties**:

| Deprecated Physical CSS | Mandatory Modern Logical Property | Operational Behavior in RTL | Operational Behavior in LTR |
| :--- | :--- | :--- | :--- |
| `margin-left` / `margin-right` | `margin-inline-start` / `margin-inline-end` | Start = Right, End = Left | Start = Left, End = Right |
| `padding-left` / `padding-right` | `padding-inline-start` / `padding-inline-end` | Start = Right, End = Left | Start = Left, End = Right |
| `left` / `right` (positioned) | `inset-inline-start` / `inset-inline-end` | Anchors to right edge | Anchors to left edge |
| `text-align: left` / `right` | `text-align: start` / `text-align: end` | Aligns right naturally | Aligns left naturally |
| `border-left` / `border-right` | `border-inline-start` / `border-inline-end` | Applies to right border | Applies to left border |
| `border-top-left-radius` | `border-start-start-radius` | Top-right corner | Top-left corner |
| `border-top-right-radius` | `border-start-end-radius` | Top-left corner | Top-right corner |
| `border-bottom-left-radius` | `border-end-start-radius` | Bottom-right corner | Bottom-left corner |
| `border-bottom-right-radius` | `border-end-end-radius` | Bottom-left corner | Bottom-right corner |
| `float: left` / `right` | `float: inline-start` / `inline-end` | Floats right | Floats left |

---

## 4. Direction-Aware Icon & Graphic Flipping Rules

In bidirectional enterprise interfaces, arbitrary icon flipping breaks user mental models. The system strictly categorizes icons based on whether their meaning is directional or universal:

```mermaid
flowchart TD
    IconCheck{"Does the Icon Represent\nDirectional Movement?"}
    IconCheck -->|Yes: Chevrons, Back/Forward, Undo/Redo| Flip["MUST Flip in RTL (transform: scaleX(-1))"]
    IconCheck -->|No: Shields, Checks, Media, Clocks, Documents| Keep["MUST NOT Flip (Preserve Physical Geometry)"]
```

### Detailed Icon Policy:

| Icon Category | Specific Icons | RTL Behavior | Rationale |
| :--- | :--- | :---: | :--- |
| **Navigation & Flow** | Back (`←`), Forward (`→`), Chevrons (`‹`, `›`), Drawer toggles | **FLIP** | Represents physical forward/backward movement through time or navigation history. |
| **Paging & Breadcrumbs** | Next page, previous page, step wizards | **FLIP** | Progress flows right-to-left in Arabic. |
| **Identity & Seals** | Zarqa University crest, ISO certification shields, security padlocks | **NO FLIP** | Official logos and legal seals have fixed brand geometry. |
| **System Status** | Checkmark (`✓`), Alert triangle (`⚠`), Cross (`✕`), Info (`ℹ`) | **NO FLIP** | Universal international symbols. |
| **Media & Timers** | Play (`▶`), Pause (`⏸`), Video scrubbers, Clock face (`🕒`) | **NO FLIP** | Media and time clocks universally operate clockwise and left-to-right. |
| **Documents & Files** | PDF badge, file sheet, download arrow (`↓`), upload arrow (`↑`) | **NO FLIP** | Vertical gravity and universal document glyphs are non-directional. |

---

## 5. Mixed-Direction Text & Technical Identifiers

ISO audit documentation frequently blends Arabic administrative text with English standard numbers, UUIDs, cryptographic digests, and clause codes. If unmanaged, the Unicode Bidirectional Algorithm (BiDi) causes punctuation scrambling and bracket inversion.

### Isolated Technical Subtrees (`unicode-bidi: isolate`)
Every technical identifier must be rendered within an isolated, explicit LTR container:

```tsx
// Architectural Pattern for Technical Tokens in Arabic Text
<span dir="ltr" className="font-mono text-xs inline-block unicode-isolate">
  {sha256Hash}
</span>
```

### Affected Token Types:
1. **SHA-256 Hashes:** `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855` (Must never wrap or flip).
2. **ISO Standard & Clause Codes:** `ISO 9001:2015 Clause 8.5.1` (Prevents the colon and clause decimal from flipping into `.1.5.8`).
3. **University Staff IDs & UUIDs:** `ZU-STAFF-48102`, `00-847291a92e104192b00-a7d91e84-00`.
4. **Jordanian Phone Numbers:** `+962 5 3821100` (The `+` sign must stay on the left of the international prefix).
5. **UTC / ISO 8601 Timestamps:** `2026-10-29T17:30:00Z`.

---

## 6. Numerical & Date Localization Standards

- **Calendar System:** **Gregorian Calendar (التاريخ الميلادي)** is the official baseline for all audit deadlines, submission timestamps, and accreditation cycles. An optional secondary Hijri display is available in user preferences.
- **Digit Presentation:**
  - Administrative tables and metrics support user-selectable digit rendering via preferences: **Western Digits (`1, 2, 3`)** (Standard in engineering and scientific faculties) or **Eastern Arabic Digits (`١، ٢، ٣`)**.
  - All cryptographic hashes, clause numbers, and technical codes **always enforce Western digits**.
- **Date Formatting:**
  - Arabic: `29 تشرين الأول 2026 — 17:30 بتوقيت الأردن`
  - English: `29 October 2026, 17:30 Jordan Time`

---

## 7. Screen Reader & Accessibility Localization (WCAG 2.2)

1. **Explicit Language Tagging on Foreign Phrases:** When English terms (such as *"Corrective Action Request (CAR)"* or *"ISO 9001:2015"*) appear within Arabic paragraphs, they are explicitly tagged with `<span lang="en">` so that screen readers switch pronunciation engines smoothly.
2. **Directional Announcements:** Screen reader alerts announce progress directionally without confusing visual terms (e.g., using "التالي" and "السابق" rather than "يمين" and "يسار").
3. **Localized Form Error Summaries:** Form validation errors are delivered in the active language with live region announcements (`aria-live="polite"`).

