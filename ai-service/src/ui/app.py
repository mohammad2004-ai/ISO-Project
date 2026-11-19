import os
import shutil
import sys
import tempfile
from datetime import date, datetime
from pathlib import Path
from typing import Any, Dict, List, Optional

# Bootstrap: Ensure project root is present on sys.path when launched as a standalone script or via streamlit
_PROJECT_ROOT = Path(__file__).resolve().parent.parent.parent
if str(_PROJECT_ROOT) not in sys.path:
    sys.path.insert(0, str(_PROJECT_ROOT))

import streamlit as st

from config.settings import settings
from src.core.models import (
    AuditFinding,
    AuditSession,
    DossierDocument,
    DossierManifest,
    SourceLocator,
)
from src.core.state_types import (
    AuditConclusionCategory,
    DocumentRole,
    HumanReviewState,
    IntakeExtractionStatus,
)
from src.agents.inference.local_engine import LocalInferenceEngine
from src.exports.docx_exporter import generate_word_audit_report
from src.exports.excel_exporter import generate_excel_audit_workbook
from src.ingestion.dossier_scanner import scan_and_ingest_directory
from src.registry.loader import registry
from src.storage.database import db_manager
from src.storage.repository import AuditRepository
from src.workflow.audit_pipeline import AuditPipeline

# Page Configuration

st.set_page_config(
    page_title="ZU-AuditIntel | نظام التدقيق الداخلي لجامعة الزرقاء",
    page_icon="🏛️",
    layout="wide",
    initial_sidebar_state="expanded",
)

# Custom RTL & University Styling
st.markdown(
    """
    <style>
    /* Local system font stack for 100% offline air-gapped compliance */
    html, body, [class*="css"], .stMarkdown, .stSelectbox, .stTextInput, .stButton, div, p, span {
        font-family: 'Segoe UI', Tahoma, Geneva, Verdana, Arial, sans-serif !important;
        direction: rtl;
        text-align: right;
    }
    
    .stApp {
        background-color: #F8FAFC;
    }
    
    .main-header {
        background: linear-gradient(135deg, #002244 0%, #003366 100%);
        color: white;
        padding: 24px 32px;
        border-radius: 12px;
        margin-bottom: 24px;
        box-shadow: 0 4px 12px rgba(0, 34, 68, 0.15);
    }
    
    .main-header h1 {
        margin: 0;
        font-size: 26px;
        font-weight: 800;
        color: #FFFFFF !important;
    }
    
    .main-header p {
        margin: 6px 0 0 0;
        font-size: 14px;
        color: #E2E8F0 !important;
    }
    
    .kpi-card {
        background: white;
        padding: 16px;
        border-radius: 10px;
        border: 1px solid #E2E8F0;
        box-shadow: 0 2px 4px rgba(0, 0, 0, 0.04);
        text-align: center;
    }
    
    .kpi-val {
        font-size: 28px;
        font-weight: 800;
        color: #003366;
    }
    
    .kpi-title {
        font-size: 13px;
        font-weight: 600;
        color: #64748B;
        margin-top: 4px;
    }
    
    .verbatim-box {
        background: #F1F5F9;
        border-right: 4px solid #003366;
        padding: 12px 16px;
        border-radius: 6px;
        font-size: 13px;
        color: #1E293B;
        margin-top: 8px;
    }
    
    .absence-box {
        background: #FEF2F2;
        border-right: 4px solid #DC2626;
        padding: 12px 16px;
        border-radius: 6px;
        font-size: 13px;
        color: #991B1B;
        margin-top: 8px;
    }
    
    .badge-conforming { background-color: #DCFCE7; color: #166534; padding: 4px 10px; border-radius: 20px; font-weight: 700; }
    .badge-missing { background-color: #FEE2E2; color: #991B1B; padding: 4px 10px; border-radius: 20px; font-weight: 700; }
    .badge-review { background-color: #FEF3C7; color: #92400E; padding: 4px 10px; border-radius: 20px; font-weight: 700; }
    .badge-potential { background-color: #FFEDD5; color: #9A3412; padding: 4px 10px; border-radius: 20px; font-weight: 700; }
    .badge-exempt { background-color: #E2E8F0; color: #475569; padding: 4px 10px; border-radius: 20px; font-weight: 700; }
    </style>
    """,
    unsafe_allow_html=True,
)


@st.cache_resource
def get_pipeline():
    repo = AuditRepository(manager=db_manager)
    return AuditPipeline(registry=registry, repository=repo), repo


pipeline, repo = get_pipeline()

# Session State Initialization
if "current_session_id" not in st.session_state:
    st.session_state.current_session_id = None
if "current_manifest" not in st.session_state:
    st.session_state.current_manifest = None
if "current_locators" not in st.session_state:
    st.session_state.current_locators = []
if "current_findings" not in st.session_state:
    st.session_state.current_findings = []

# Main Banner
st.markdown(
    """
    <div class="main-header">
        <h1>جامعة الزرقاء — نظام التدقيق الداخلي الذكي (ZU-AuditIntel)</h1>
        <p>نظام تدقيق الجودة الشامل لكافة كليات وعمادات ودوائر ومراكز الجامعة | ISO 21001:2025 (EOMS) & ISO 9001:2015</p>
    </div>
    """,
    unsafe_allow_html=True,
)

# Sidebar
with st.sidebar:
    st.markdown("### 📋 بيانات الجلسة الحالية")
    if st.session_state.current_session_id:
        sess_data = repo.get_audit_session(st.session_state.current_session_id)
        if sess_data:
            st.success(f"**الجلسة النشطة:** `{sess_data['session_id']}`")
            st.write(f"**الجهة:** {sess_data['entity_id']}")
            st.write(f"**القائمة:** {sess_data['checklist_id']}")
            st.write(f"**المدقق:** {sess_data['lead_auditor']}")
            st.write(f"**التاريخ:** {sess_data['audit_date']}")
    else:
        st.info("لم يتم بدء أو اختيار جلسة بعد.")

    st.markdown("---")
    st.markdown("### 🤖 محرك الاستدلال والوكلاء (Multi-Agent)")
    engine_diag = LocalInferenceEngine()
    health = engine_diag.check_health()
    if health.is_connected and health.is_model_ready:
        st.success(f"🟢 **المحرك المحلي متصل:** `{health.active_model}`")
        st.caption(f"زمن الاستجابة: {health.latency_ms}ms | المنفذ: {health.host}")
    else:
        st.warning("🟠 **النموذج المحلي غير متاح** (وضع الحماية الحتمية)")
        st.caption(health.error_message or "محرك Ollama المحلي غير متصل")

    use_multi_agent = st.toggle("تفعيل منظومة الوكلاء المتعددين", value=True)

    st.markdown("---")
    st.markdown("### 🛡️ محددات النزاهة المؤسسية")
    st.caption("• علامة الشرطية (**) لا تُعفى تلقائياً.")
    st.caption("• غياب الدليل لا يُعد تلقائياً عدم مطابقة مؤكدة.")
    st.caption("• نسبة التطابق هي آلية استرجاع وليست برهان امتثال.")
    st.caption("• كافة المعالجات تتم محلياً دون إرسال وثائق للخارج.")


# Application Navigation Tabs
tab_setup, tab_intake, tab_eval, tab_review, tab_export, tab_traces = st.tabs(
    [
        "1. إعداد الجلسة 🏛️",
        "2. استيراد ملف الأدلة 📁",
        "3. تقييم المطابقة والاستدلال 🔍",
        "4. المراجعة البشرية والاعتماد ✍️",
        "5. تصدير التقارير الرسمية 📄",
        "6. سجل تفكير الوكلاء 🤖",
    ]
)


# ==============================================================================
# TAB 1: Session Setup
# ==============================================================================
with tab_setup:
    st.markdown("### 🏛️ إعداد وتوثيق جلسة تدقيق داخلي جديدة")
    st.write("يدعم النظام كافة تشكيلات جامعة الزرقاء: الكليات، الأقسام، العمادات، الدوائر الإدارية، المراكز والعيادات.")

    col1, col2 = st.columns(2)
    entities = registry.list_entities()
    checklists = registry.list_checklists()
    standards = registry.list_standards()

    with col1:
        entity_options = {e.entity_id: f"{e.name_ar} ({e.entity_type.ar_label})" for e in entities}
        selected_entity_id = st.selectbox(
            "اختر الجهة الخاضعة للتدقيق (Entity):",
            options=list(entity_options.keys()),
            format_func=lambda x: entity_options[x],
            index=0,
        )

        lead_auditor = st.text_input("اسم رئيس فريق التدقيق:", value="د. إبراهيم - مدقق جودة أول")
        audit_date = st.date_input("تاريخ التدقيق:", value=date.today())

    with col2:
        checklist_options = {c.checklist_id: f"{c.title_ar} (إصدار {c.version})" for c in checklists}
        selected_checklist_id = st.selectbox(
            "اختر قائمة الفحص المعتمدة (Checklist):",
            options=list(checklist_options.keys()),
            format_func=lambda x: checklist_options[x],
            index=0,
        )

        std_options = {s.standard_id: f"{s.standard_name_ar} ({s.standard_name_en} - {s.edition_year})" for s in standards}
        selected_standard_id = st.selectbox(
            "المعيار المرجعي:",
            options=list(std_options.keys()),
            format_func=lambda x: std_options[x],
            index=0,
        )

        audit_team = st.text_input("أعضاء فريق التدقيق:", value="لجنة التدقيق الداخلي والاعتماد الأكاديمي")

    if st.button("🚀 إنشاء وتثبيت جلسة التدقيق في قاعدة البيانات", type="primary"):
        session = pipeline.create_session(
            entity_id=selected_entity_id,
            checklist_id=selected_checklist_id,
            standard_id=selected_standard_id,
            standard_edition="2025",
            lead_auditor=lead_auditor,
            audit_team=audit_team,
        )
        st.session_state.current_session_id = session.session_id
        st.session_state.current_manifest = None
        st.session_state.current_locators = []
        st.session_state.current_findings = []
        st.success(f"تم إنشاء وتوثيق الجلسة بنجاح! معرّف الجلسة: `{session.session_id}`")
        st.rerun()

# ==============================================================================
# TAB 2: Dossier Intake
# ==============================================================================
with tab_intake:
    st.markdown("### 📁 استيراد وتوثيق ملف الأدلة والوثائق (Dossier Intake)")
    st.info("يتم فحص الوثائق محلياً مع احتساب البصمة الرقمية (SHA-256) واستبعاد ملفات القفل المؤقتة (`~$`) والتعامل مع الملفات الممسوحة ضوئياً.")

    if not st.session_state.current_session_id:
        st.warning("يرجى إنشاء جلسة تدقيق أو تحديدها من التبويب الأول أولاً.")
    else:
        st.write(f"الجلسة النشطة: **`{st.session_state.current_session_id}`**")

        intake_mode = st.radio(
            "طريقة تزويد ملف الأدلة:",
            ["مسار مجلد محلي على الجهاز (Local Folder Selector)", "رفع ملفات مباشرة (File Upload)"],
            horizontal=True,
        )

        if intake_mode == "مسار مجلد محلي على الجهاز (Local Folder Selector)":
            col_p1, col_p2 = st.columns([3, 1])
            with col_p1:
                # Default suggestion pointing to reference dir or Downloads
                default_path = str(Path("LAST DRAFTقوائم الفحص").resolve())
                dossier_folder_input = st.text_input(
                    "حدد مسار المجلد المحلي الذي يحتوي وثائق الأدلة:",
                    value=default_path,
                    help="يمكنك إدخال أي مسار مجلد محلي يحتوي ملفات DOCX أو PDF للمعاينة.",
                )

            with col_p2:
                st.write("")
                st.write("")
                scan_btn = st.button("🔍 مسح ومعالجة المجلد", type="primary")

            if scan_btn:
                p = Path(dossier_folder_input)
                if not p.is_dir():
                    st.error(f"المسار المدخل غير موجود أو ليس مجلداً: {dossier_folder_input}")
                else:
                    with st.spinner("جاري فحص الوثائق واحتساب البصمات واستخراج المواضع..."):
                        manifest, locators = pipeline.ingest_dossier(st.session_state.current_session_id, p)
                        st.session_state.current_manifest = manifest
                        st.session_state.current_locators = locators
                        st.success(f"تم استيراد ومعالجة {manifest.total_documents} وثيقة بنجاح! تم استخراج {len(locators)} موضع نصي وجدولي.")
                        st.rerun()

        else:
            # File Upload Mode
            uploaded_files = st.file_uploader(
                "اسحب وأفلت وثائق التدقيق هنا (Word, PDF, CSV):",
                accept_multiple_files=True,
                type=["docx", "pdf", "csv"],
            )

            if uploaded_files and st.button("📥 استيراد الملفات المرفوعة إلى الجلسة", type="primary"):
                # Save uploaded files into a safe session staging folder
                staging_dir = Path(settings.SCRATCH_DIR) / f"upload_{st.session_state.current_session_id}"
                staging_dir.mkdir(parents=True, exist_ok=True)

                for up_file in uploaded_files:
                    # Ignore Office lock files if uploaded
                    if up_file.name.startswith("~$"):
                        continue
                    dest_file = staging_dir / up_file.name
                    with open(dest_file, "wb") as f:
                        f.write(up_file.getbuffer())

                with st.spinner("جاري استخراج وتحليل الوثائق المرفوعة..."):
                    manifest, locators = pipeline.ingest_dossier(st.session_state.current_session_id, staging_dir)
                    st.session_state.current_manifest = manifest
                    st.session_state.current_locators = locators
                    st.success(f"تم بنجاح تحليل {manifest.total_documents} وثيقة مستوردة واستخراج {len(locators)} موضع نصي.")
                    st.rerun()

        # Display Ingested Manifest Details
        if st.session_state.current_manifest:
            m = st.session_state.current_manifest
            st.markdown("#### 📜 وثيقة ملف الأدلة المعتمدة (Dossier Manifest)")
            st.code(f"Manifest Hash (SHA-256): {m.manifest_hash_sha256}\nTotal Documents: {m.total_documents}")

            doc_rows = []
            for d in m.documents:
                status_icon = "✅" if d.intake_status == IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED else "⚠️"
                doc_rows.append(
                    {
                        "الحالة": f"{status_icon} {d.intake_status.ar_label}",
                        "اسم الملف": d.original_filename,
                        "الحجم (KB)": round(d.file_size_bytes / 1024, 1),
                        "عدد الصفحات": d.page_count,
                        "الجداول": d.table_count,
                        "الفقرات": d.paragraph_count,
                        "ملاحظات الاستخراج": d.ocr_status_message or "",
                        "بصمة الملف SHA-256": d.file_hash_sha256[:16] + "...",
                    }
                )
            st.dataframe(doc_rows, use_container_width=True)

# ==============================================================================
# TAB 3: Audit Evaluation
# ==============================================================================
with tab_eval:
    st.markdown("### 🔍 تقييم المطابقة والاستدلال الذكي (Audit Evaluation)")

    if not st.session_state.current_session_id:
        st.warning("يرجى تهيئة الجلسة أولاً.")
    else:
        col_e1, col_e2 = st.columns([3, 1])
        with col_e1:
            if use_multi_agent:
                st.info("🤖 **الوضع المفعل:** منظومة الوكلاء المتعددين (Orchestrator + 4 Agents) مع حلقة التحقق والنقد العكسي.")
            else:
                st.write("يقوم المحرك بتطبيق نموذج النتائج خماسي الطبقات مع الفصل الحازم بين غياب الأدلة وحالات عدم المطابقة المؤكدة.")
        with col_e2:
            run_eval_btn = st.button("⚡ تشغيل التدقيق والمطابقة", type="primary")

        if run_eval_btn:
            spinnerText = (
                "جاري تشغيل وكيل التنسيق (Lead Orchestrator) واستدعاء وكلاء الانطباق، واستخراج الأدلة، وتقييم الفجوات، والتدقيق الناقد..."
                if use_multi_agent
                else "جاري فحص المعايير، وحل الانطباق، واسترجاع المرشحات، وتقييم كفاية الأدلة..."
            )
            with st.spinner(spinnerText):
                findings = pipeline.run_audit(
                    session_id=st.session_state.current_session_id,
                    existing_manifest=st.session_state.current_manifest,
                    existing_locators=st.session_state.current_locators,
                    use_multi_agent=use_multi_agent,
                )
                st.session_state.current_findings = findings
                st.success(f"تم إنجاز التقييم بنجاح لـ {len(findings)} معيار تدقيق عبر المنظومة!")
                st.rerun()


        # Display Evaluation Dashboard
        if not st.session_state.current_findings and st.session_state.current_session_id:
            db_fnds = pipeline.get_findings(st.session_state.current_session_id)
            if db_fnds:
                # Reload findings from repository
                st.session_state.current_findings = [AuditFinding(**f) for f in db_fnds]

        if st.session_state.current_findings:
            fnds = st.session_state.current_findings

            # KPI Summary Cards
            c_conf = sum(1 for f in fnds if f.conclusion_category == AuditConclusionCategory.CONFORMING)
            c_miss = sum(1 for f in fnds if f.conclusion_category == AuditConclusionCategory.EVIDENCE_NOT_PROVIDED)
            c_pot = sum(1 for f in fnds if f.conclusion_category == AuditConclusionCategory.POTENTIAL_NONCONFORMITY)
            c_rev = sum(1 for f in fnds if f.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW)
            c_na = sum(1 for f in fnds if f.conclusion_category == AuditConclusionCategory.NOT_APPLICABLE)

            kpi_cols = st.columns(5)
            kpi_cols[0].markdown(f"<div class='kpi-card'><div class='kpi-val'>{c_conf}</div><div class='kpi-title'>مطابق (Conforming)</div></div>", unsafe_allow_html=True)
            kpi_cols[1].markdown(f"<div class='kpi-card'><div class='kpi-val' style='color:#DC2626;'>{c_miss}</div><div class='kpi-title'>أدلة غير متوفرة بالنظام</div></div>", unsafe_allow_html=True)
            kpi_cols[2].markdown(f"<div class='kpi-card'><div class='kpi-val' style='color:#EA580C;'>{c_pot}</div><div class='kpi-title'>عدم مطابقة محتملة</div></div>", unsafe_allow_html=True)
            kpi_cols[3].markdown(f"<div class='kpi-card'><div class='kpi-val' style='color:#D97706;'>{c_rev}</div><div class='kpi-title'>يتطلب مراجعة بشرية</div></div>", unsafe_allow_html=True)
            kpi_cols[4].markdown(f"<div class='kpi-card'><div class='kpi-val' style='color:#64748B;'>{c_na}</div><div class='kpi-title'>غير منطبق معفى</div></div>", unsafe_allow_html=True)

            st.markdown("---")

            # Filter Controls
            f_col1, f_col2 = st.columns([1, 2])
            with f_col1:
                cat_filter = st.selectbox(
                    "تصفية حسب نتيجة التدقيق:",
                    options=["الكل"] + [c.ar_label for c in AuditConclusionCategory],
                )
            with f_col2:
                search_q = st.text_input("بحث نصي في المعايير والنتائج:")

            # Render Findings List
            for fnd in fnds:
                cat_ar = fnd.conclusion_category.ar_label if hasattr(fnd.conclusion_category, "ar_label") else str(fnd.conclusion_category)
                if cat_filter != "الكل" and cat_ar != cat_filter:
                    continue
                if search_q and search_q not in fnd.criteria_text and search_q not in fnd.summary_ar and search_q not in fnd.item_code:
                    continue

                badge_class = "badge-conforming"
                if fnd.conclusion_category == AuditConclusionCategory.EVIDENCE_NOT_PROVIDED:
                    badge_class = "badge-missing"
                elif fnd.conclusion_category in [AuditConclusionCategory.REQUIRES_HUMAN_REVIEW, AuditConclusionCategory.OBSERVATION]:
                    badge_class = "badge-review"
                elif fnd.conclusion_category == AuditConclusionCategory.POTENTIAL_NONCONFORMITY:
                    badge_class = "badge-potential"
                elif fnd.conclusion_category == AuditConclusionCategory.NOT_APPLICABLE:
                    badge_class = "badge-exempt"

                with st.expander(f"【{fnd.item_code}】 {fnd.criteria_text} — بند {fnd.clause_reference}"):
                    st.markdown(f"**النتيجة المقترحة:** <span class='{badge_class}'>{cat_ar}</span> &nbsp;&nbsp; | &nbsp;&nbsp; **حالة الاعتماد:** `{fnd.review_state.ar_label}`", unsafe_allow_html=True)
                    st.write(f"**الملخص والمسوّغ المؤسسي:** {fnd.summary_ar}")

                    # Display Matched Evidence or Absence Record
                    if fnd.verification_details and fnd.verification_details.matched_locators:
                        st.markdown("**مواضع الاستدلال الداعمة المكتشفة:**")
                        for loc in fnd.verification_details.matched_locators[:3]:
                            st.markdown(
                                f"<div class='verbatim-box'>"
                                f"<b>📄 الملف:</b> {loc.original_filename} (صفحة {loc.page_number})<br>"
                                f"<b>📌 الاقتباس الحرفي من الوثيقة:</b> «{loc.verbatim_text}»"
                                f"</div>",
                                unsafe_allow_html=True,
                            )
                        st.caption(f"درجة التقارب النصي للمفردات: {fnd.verification_details.candidate_similarity_score:.2f} (تنبيه: مؤشر فهرسة استرجاعي وليس برهاناً تلقائياً على المطابقة)")

                    elif fnd.absence_provenance:
                        rec = fnd.absence_provenance
                        st.markdown(
                            f"<div class='absence-box'>"
                            f"<b>🛡️ سجل إثبات الغياب (Absence Provenance Record):</b> {rec.absence_record_id}<br>"
                            f"<b>مسوّغ الغياب:</b> {rec.explanatory_rationale}<br>"
                            f"<b>بصمة ملف الأدلة المفحوص:</b> <code>{rec.dossier_manifest_hash[:20]}...</code> (فحص {len(rec.evaluated_document_hashes)} ملفات)<br>"
                            f"<b>الكلمات المفتاحية المفحوصة:</b> {', '.join(rec.queries_executed)}<br>"
                            f"<i>قاعدة النزاهة: لم يتم تصنيع أي موضع استدلال زائف (Zero Fake Locators). القرار النهائي للمدقق.</i>"
                            f"</div>",
                            unsafe_allow_html=True,
                        )

# ==============================================================================
# TAB 4: Human Review & Hash Chaining
# ==============================================================================
with tab_review:
    st.markdown("### ✍️ مراجعة واعتماد رئيس فريق التدقيق (Tamper-Evident Review)")
    st.write("كافة قرارات التعديل والاعتماد تُسجل ضمن سجل مشفر ومترابط بسلسلة بصمات SHA-256 لمنع التلاعب وتوثيق المسؤولية المهنية.")

    if not st.session_state.current_session_id:
        st.warning("يرجى تهيئة الجلسة أولاً.")
    else:
        fnds = st.session_state.current_findings
        if not fnds:
            db_fnds = pipeline.get_findings(st.session_state.current_session_id)
            if db_fnds:
                fnds = [AuditFinding(**f) for f in db_fnds]
                st.session_state.current_findings = fnds

        if not fnds:
            st.info("لا توجد نتائج مسجلة بالجلسة بعد. يرجى تشغيل التدقيق من التبويب السابق.")
        else:
            col_r1, col_r2 = st.columns([1, 1])

            with col_r1:
                fnd_dict = {f.finding_id: f"【{f.item_code}】 {f.criteria_text} ({f.conclusion_category.ar_label})" for f in fnds}
                selected_finding_id = st.selectbox(
                    "اختر المعيار المطلوب مراجعته أو تعديل تصنيفه:",
                    options=list(fnd_dict.keys()),
                    format_func=lambda x: fnd_dict[x],
                )

                selected_fnd = next(f for f in fnds if f.finding_id == selected_finding_id)
                st.markdown(f"**التصنيف الحالي:** `{selected_fnd.conclusion_category.ar_label}`")
                st.markdown(f"**نص المعيار:** {selected_fnd.criteria_text}")

                new_category = st.selectbox(
                    "القرار النهائي المعتمد للمدقق:",
                    options=[
                        AuditConclusionCategory.CONFORMING,
                        AuditConclusionCategory.VERIFIED_NONCONFORMITY,
                        AuditConclusionCategory.POTENTIAL_NONCONFORMITY,
                        AuditConclusionCategory.NOT_APPLICABLE,
                        AuditConclusionCategory.OBSERVATION,
                        AuditConclusionCategory.OPPORTUNITY_FOR_IMPROVEMENT,
                        AuditConclusionCategory.EVIDENCE_NOT_PROVIDED,
                    ],
                    format_func=lambda c: c.ar_label,
                )

                auditor_reason = st.text_area(
                    "مسوّغ قرار المدقق (إلزامي للتوثيق والنزاهة):",
                    value=selected_fnd.auditor_decision_rationale or "",
                    placeholder="بيّن الأساس المهني أو المستند الميداني المعتمد لهذا القرار...",
                )

                col_b1, col_b2 = st.columns(2)
                with col_b1:
                    actor_name = st.text_input("اسم المدقق المعتمد:", value="د. إبراهيم - مدقق أول")
                with col_b2:
                    actor_role = st.selectbox("الصفة الوظيفية:", ["LEAD_AUDITOR", "AUDIT_MEMBER", "QA_DIRECTOR"])

                if st.button("🔒 اعتماد وتثبيت القرار بسلسلة الكتل (Commit Override)", type="primary"):
                    if not auditor_reason.strip():
                        st.error("مسوّغ القرار إلزامي ولا يمكن اعتماد تعديل دون توثيق السبب.")
                    else:
                        entry = pipeline.record_human_override(
                            session_id=st.session_state.current_session_id,
                            finding_id=selected_finding_id,
                            new_category=new_category,
                            actor_username=actor_name,
                            actor_role=actor_role,
                            override_reason=auditor_reason.strip(),
                        )
                        st.success(f"تم تسجيل القرار بنجاح! رقم التسلسل #{entry.entry_sequence} والبصمة المشفرة: `{entry.entry_hash_sha256[:20]}...`")
                        # Refresh findings in session state
                        db_fnds = pipeline.get_findings(st.session_state.current_session_id)
                        st.session_state.current_findings = [AuditFinding(**f) for f in db_fnds]
                        st.rerun()

            with col_r2:
                st.markdown("#### 🔗 سجل المراجعة وسلسلة البصمات (Cryptographic Ledger)")
                is_valid, msg = pipeline.verify_integrity(st.session_state.current_session_id)
                if is_valid:
                    st.success(f"🛡️ **سلامة السجل:** {msg}")
                else:
                    st.error(f"⚠️ **تحذير أمني:** {msg}")

                hist_entries = repo.get_session_audit_trail(st.session_state.current_session_id)
                if hist_entries:
                    st.dataframe(
                        [
                            {
                                "#": e["entry_sequence"],
                                "المعيار": e["finding_id"],
                                "السابق": e["previous_category"],
                                "الجديد": e["new_category"],
                                "المدقق": e["actor_username"],
                                "المسوّغ": e["override_reason"],
                                "بصمة السجل": e["entry_hash_sha256"][:12] + "...",
                            }
                            for e in hist_entries
                        ],
                        use_container_width=True,
                    )
                else:
                    st.caption("لم تُسجل أي تعديلات بشرية على هذه الجلسة حتى الآن.")

# ==============================================================================
# TAB 5: Report Exports
# ==============================================================================
with tab_export:
    st.markdown("### 📄 تصدير التقارير الرسمية وسجلات التدقيق المعتمدة")
    st.write("توليد وثائق رسمية مطابقة لهوية جامعة الزرقاء وجداول إكسل تفصيلية للمصفوفة وخطة الإجراءات.")

    if not st.session_state.current_session_id:
        st.warning("يرجى تهيئة الجلسة أولاً.")
    else:
        sess_data = repo.get_audit_session(st.session_state.current_session_id)
        fnds = st.session_state.current_findings
        if not fnds:
            db_fnds = pipeline.get_findings(st.session_state.current_session_id)
            if db_fnds:
                fnds = [AuditFinding(**f) for f in db_fnds]
                st.session_state.current_findings = fnds

        if not fnds:
            st.info("يرجى تشغيل التقييم من التبويب الثالث لتوليد النتائج قبل التصدير.")
        else:
            session_obj = AuditSession(**sess_data)
            entity_obj = registry.get_entity(session_obj.entity_id)
            chk_obj = registry.get_checklist(session_obj.checklist_id)
            entity_name = entity_obj.name_ar if entity_obj else session_obj.entity_id
            chk_title = chk_obj.title_ar if chk_obj else session_obj.checklist_id

            col_exp1, col_exp2 = st.columns(2)

            with col_exp1:
                st.markdown("#### 📘 تقرير التدقيق الرسمي في وورد (Word .docx)")
                st.write("ملف منسق رسمياً يتضمن الترويسة المؤسسية، بيانات الجلسة، ملخص المؤشرات، جدول النتائج التفصيلي، وبلوك التوقيعات.")
                docx_bytes = generate_word_audit_report(
                    session=session_obj,
                    entity_name_ar=entity_name,
                    checklist_title_ar=chk_title,
                    manifest=st.session_state.current_manifest,
                    findings=fnds,
                )

                st.download_button(
                    label="⬇️ تحميل تقرير التدقيق الرسمي (Word .docx)",
                    data=docx_bytes,
                    file_name=f"تقرير_تدقيق_جامعة_الزرقاء_{session_obj.entity_id}_{session_obj.audit_date}.docx",
                    mime="application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                    type="primary",
                )

            with col_exp2:
                st.markdown("#### 📊 سجل ومصفوفة التدقيق في إكسل (Excel .xlsx)")
                st.write("مصنف متكامل يضم: ملخص المؤشرات (Sheet 1)، سجل المعايير والأدلة والاستدلالات الحرفية (Sheet 2)، وسجل التعديلات المشفر (Sheet 3).")
                hist_entries = repo.get_session_audit_trail(session_obj.session_id)
                excel_bytes = generate_excel_audit_workbook(
                    session=session_obj,
                    entity_name_ar=entity_name,
                    checklist_title_ar=chk_title,
                    manifest=st.session_state.current_manifest,
                    findings=fnds,
                    review_history=hist_entries,
                )

                st.download_button(
                    label="⬇️ تحميل مصنف مصفوفة التدقيق (Excel .xlsx)",
                    data=excel_bytes,
                    file_name=f"مصفوفة_تدقيق_جامعة_الزرقاء_{session_obj.entity_id}_{session_obj.audit_date}.xlsx",
                    mime="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    type="primary",
                )

# ==============================================================================
# TAB 6: Agent Traces & Intelligence Reasoning Logs
# ==============================================================================
with tab_traces:
    st.markdown("### 🕸️ منظومة الوكلاء المتعددين عبر LangGraph StateGraph")
    st.write("سجل تدقيق شفاف لمسار الرسم البياني الموجه (Directed Graph) وحفظ الحالة ونقاط التفتيش (Checkpoints).")

    with st.expander("🗺️ استعراض مخطط الرسم البياني ومسار تدفق القرارات (LangGraph Architecture)", expanded=False):
        st.markdown("""
        **عقد الرسم البياني (LangGraph StateGraph Nodes):**
        1. **`Applicability & Governance`**: فحص الانطباق، واستثناءات الوحدات، وعزل البنود الشرطية `**`.
        2. **`Evidence Retrieval & Citation`**: استخراج الشواهد الحرفية والتحقق من تطابقها مع محددات المصادر.
        3. **`Compliance Analysis`**: تحليل الفجوة وصياغة مقترح الامتثال (باستخدام LLM محلي أو حوكمة حتمية).
        4. **`Verification Critic`**: فحص خصومي للاقتباسات الحرفية، وفصل التشابه عن المطابقة، وإدارة إعادة المحاولة.
        5. **`Human Review Gate`**: بوابة الحوكمة الإجبارية لتجميد النتائج غير المحسومة للمدقق البشري.
        6. **`Finalization & Persistence`**: صياغة النتيجة النهائية وتوثيق سجل التتبع ونقاط التفتيش.
        
        *ملاحظة:* نقاط التفتيش (Checkpoints) محفوظة في قاعدة بيانات منفصلة لاستئناف التنفيذ، ولا تُمثل بديلاً عن سجل التدقيق المشفر SHA-256.
        """)

    if not st.session_state.current_session_id:
        st.info("يرجى اختيار جلسة تدقيق للاطلاع على مسار تفكير الوكلاء.")
    else:
        traces = pipeline.get_agent_traces(st.session_state.current_session_id)
        if not traces:
            st.info("لم يتم تسجيل أي استدعاءات وكلاء لهذه الجلسة بعد. يرجى تشغيل التدقيق أولاً.")
        else:
            t_col1, t_col2, t_col3, t_col4 = st.columns(4)
            t_col1.metric("إجمالي خطوات الوكلاء", len(traces))
            success_count = sum(1 for t in traces if t.get("status") == "SUCCESS")
            retry_count = sum(1 for t in traces if t.get("status") == "RETRY_REQUESTED")
            degraded_count = sum(1 for t in traces if t.get("status") == "DEGRADED_NO_LLM")
            t_col2.metric("استدعاءات ناجحة", success_count)
            t_col3.metric("اعتراضات وتدقيق ناقد (Retries)", retry_count)
            t_col4.metric("حماية حتمية بدون LLM", degraded_count)

            st.markdown("---")
            trace_rows = []
            for t in traces:
                trace_rows.append(
                    {
                        "الوكيل": t.get("agent_role"),
                        "المعيار": t.get("criterion_id"),
                        "الحالة": t.get("status"),
                        "النموذج": t.get("model_name") or "قواعد حتمية",
                        "الزمن (ms)": t.get("execution_time_ms", 0.0),
                        "قرار الناقد": t.get("critic_verdict") or "-",
                        "ملاحظات الناقد / النتيجة": t.get("critic_notes") or t.get("output_summary", ""),
                        "وقت التنفيذ": t.get("created_at"),
                    }
                )
            st.dataframe(trace_rows, use_container_width=True)

