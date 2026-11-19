# ZU-ISO-System — Frontend Design Review & User Approval Checklist

> **Document ID:** `FRONTEND-DOC-08`  
> **Status:** Refined Preliminary Design Baseline — Pending User Review & Confirmation  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)

---

## 1. Purpose of this Review Gate

This document serves as the formal **Approval Gate** for **Phase 1B: Frontend Design Specification (Refined Baseline)**. In accordance with project instructions, **zero application coding or scaffolding will occur until the user has reviewed, provided feedback on, and approved this specification**.

---

## 2. Key Design Decisions: Approved vs. Provisional vs. Unresolved

| Architecture / Design Area | Specification Baseline | Status | Confirmation Context |
| :--- | :--- | :---: | :--- |
| **Framework & Architecture** | React 18+ with TypeScript (Strict Mode), CSS Logical Properties, Vite. | **APPROVED** | Baseline ratified in Phase 1. |
| **Backend & Authority** | ASP.NET Core 9 Modular Monolith (C#) owns all auth, state, and decisions. | **APPROVED** | Baseline ratified in Phase 1. |
| **Language & Direction** | Arabic (`ar`) as primary default; `dir="rtl"` as root direction; English toggle (`dir="ltr"`). | **APPROVED PRELIMINARY** | Approved as baseline direction. |
| **Audit Workspace** | Resizable 45%/55% Split-Pane on desktop; Segmented toggle tabs on mobile. | **APPROVED PRELIMINARY** | Approved as baseline direction. |
| **AI Advisory UX** | Collapsible card with prominent dual-language non-binding disclaimer banner. | **APPROVED PRELIMINARY** | Approved as baseline direction. |
| **Audit Closure & Reopening** | Only Quality Manager may close (`ReadyForClosure → Closed`) or reopen (`Closed → Reopened`) an audit. | **PROPOSED RULE** | Provisionally approved by user; pending confirmation against university policy. |
| **Refined Color Palette** | Primary Blue (`#2570D8`), Accessible Blue CTA (`#1D58A7`), Heritage Brown (`#4D372C`). | **PROVISIONAL PROPOSAL** | Inspired by ZU legacy references; pending formal brand guide verification. |
| **Task Handover Policy** | Manual, task-by-task disposition administered by Quality Manager. | **PROVISIONAL PROPOSAL** | Selected by user; pending formal university administrative bylaw confirmation. |
| **ISO 21001 Edition** | ISO 21001:2018 flagged as requiring verification against applicable official standard & ZU requirements. | **FLAGGED FOR VERIFICATION** | **Requires formal confirmation of edition and university accreditation scope.** |
| **File Upload Quotas** | Maximum 50 MB per file; strict whitelist (PDF, DOCX, XLSX, PNG, JPG). | **PROVISIONAL PROPOSAL** | Recommended baseline. |
| **Institutional SSO** | Microsoft Entra ID / Office 365 vs On-Premise Active Directory/LDAP. | **UNRESOLVED** | Pending IT Center infrastructure specifications. |
| **Production Storage** | University SAN / NAS vs MinIO / Ceph S3-compatible cluster. | **UNRESOLVED** | Pending IT Center infrastructure specifications. |

---

## 3. Concrete Review Questions for the User

Please review the following 5 specific questions and confirm your preferences:

### Question 1: Refined Color Palette Confirmation
> We have refined the color tokens to directly utilize the university's legacy references: **Primary Blue (`#2570D8`)**, **Accessible Dark Blue for CTA Buttons (`#1D58A7` - Contrast 6.7:1)**, and **Restrained Heritage Brown (`#4D372C` - Contrast 10.3:1)** alongside clean neutral surfaces.  
> *Do you confirm this refined palette as the provisional visual baseline for future prototyping?*

### Question 2: Manual Task-by-Task Handover Confirmation
> In accordance with your decision, the Quality Officer replacement modal now guides the Quality Manager through an **itemized, task-by-task review** where every open draft and CAR reply is assigned an individual disposition (Reassign to new officer, Archive, or Escalate to Dean) with mandatory justification notes, while permanently preserving previous author identities.  
> *Do you confirm this manual task-by-task handover flow as the provisional approved model?*

### Question 3: Workspace Split-Pane Resizing Constraints
> We have configured the 45% / 55% split-pane with:
> - Draggable and keyboard-accessible divider (`Left/Right Arrow` in 5% increments).
> - Hard minimum limits: 320px for Checklist Tree, 420px for Document Viewer.
> - Automatic fallback to segmented tabs on screens narrower than 1024px.  
> *Does this behavior meet your requirements for both office desktop monitors and portable laptops?*

### Question 4: Collapsible AI Advisory Card
> The AI card features a prominent header toggle (`[▲ طي]` / `[▼ توسيع]`), remembers its state during the session, and displays the exact required text:  
> *"توصية استشارية من الذكاء الاصطناعي — لا تمثل قرار امتثال نهائيًا."*  
> *"AI Advisory — Not a Final Compliance Decision."*  
> *Do you approve this presentation?*

### Question 5: Authorization to Hold Implementation
> Do you confirm that the design documentation in `docs/frontend-design/` is sufficiently complete to conclude the design phase, and that implementation will remain paused until your explicit instruction to begin scaffolding?

---

## 4. User Sign-Off Checklist

Before proceeding to any future frontend implementation:

- [ ] **I have reviewed the refined design documents in `docs/frontend-design/`.**
- [ ] **I confirm the refined color palette (`#2570D8`, `#1D58A7`, `#4D372C`) as a provisional baseline.**
- [ ] **I approve the manual task-by-task handover process administered by the Quality Manager.**
- [ ] **I approve the resizable 45/55 split-pane workspace and mobile segmented tabs.**
- [ ] **I approve the collapsible AI advisory card and its dual-language disclaimer.**
- [ ] **I understand that no application code will be generated until I give explicit instruction to begin implementation.**

---

*Refined review submitted for user consideration on October 29, 2026.*
