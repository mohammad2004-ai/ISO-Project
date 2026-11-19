from pathlib import Path
import pytest
import yaml

from src.core.state_types import EntityType, GovernanceStatus
from src.registry.loader import DeclarativeRegistry


def test_registry_loads_default_definitions():
    reg = DeclarativeRegistry()

    # Entities
    entities = reg.list_entities()
    assert len(entities) >= 3
    entity_ids = [e.entity_id for e in entities]
    assert "ZU-ENT-IT" in entity_ids
    assert "ZU-ENT-PROC" in entity_ids
    assert "ZU-ENT-HEALTH" in entity_ids

    # Check IT profile
    it_entity = reg.get_entity("ZU-ENT-IT")
    assert it_entity is not None
    assert it_entity.entity_type == EntityType.ACADEMIC_FACULTY
    assert it_entity.operational_profile.get("manages_academic_curricula") is True

    # Checklists
    checklists = reg.list_checklists()
    assert len(checklists) >= 2
    col_chk = reg.get_checklist("ZU-CHK-COLLEGE-2026")
    assert col_chk is not None
    assert len(col_chk.items) >= 25

    # Check conditional criteria flags
    item_23 = next((i for i in col_chk.items if i.get("sequence_order") == 23), None)
    assert item_23 is not None
    assert item_23.get("is_conditional_flag") is True
    assert item_23.get("applicability_rule_id") == "RULE-CALIB-01"

    # Standards
    standards = reg.list_standards()
    assert len(standards) >= 2
    iso21001 = reg.get_standard("ZU-STD-ISO21001")
    assert iso21001 is not None
    assert iso21001.governance_status == GovernanceStatus.DOCUMENTED_IN_WORKING_DRAFT


def test_zero_code_dynamic_entity_registration(tmp_path):
    """Asserts that adding a new entity YAML dynamically loads without any code change."""
    defs_dir = tmp_path / "definitions"
    ent_dir = defs_dir / "entities"
    ent_dir.mkdir(parents=True)

    new_entity_yaml = {
        "entity_id": "ZU-ENT-ENG",
        "name_ar": "كلية الهندسة والتكنولوجيا",
        "name_en": "Faculty of Engineering",
        "entity_type": "ACADEMIC_FACULTY",
        "parent_id": "ZU-ROOT",
        "is_active": True,
        "operational_profile": {
            "operates_teaching_laboratories": True,
            "operates_high_precision_calibration_labs": True,
        },
        "assigned_checklists": [
            {"checklist_template_id": "ZU-CHK-COLLEGE-2026", "version": "2026.1"}
        ],
    }

    yaml_file = ent_dir / "faculty_eng.yaml"
    with open(yaml_file, "w", encoding="utf-8") as f:
        yaml.dump(new_entity_yaml, f, allow_unicode=True)

    # Initialize registry pointing to temporary definitions directory
    dyn_reg = DeclarativeRegistry(definitions_dir=defs_dir)
    eng_entity = dyn_reg.get_entity("ZU-ENT-ENG")

    assert eng_entity is not None
    assert eng_entity.name_ar == "كلية الهندسة والتكنولوجيا"
    assert eng_entity.operational_profile.get("operates_high_precision_calibration_labs") is True
