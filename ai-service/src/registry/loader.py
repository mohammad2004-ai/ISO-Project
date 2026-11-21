import os
from pathlib import Path
from types import MappingProxyType
from typing import Any, Dict, List, Mapping, Optional, Sequence, Tuple
import yaml

from config.logging_config import logger
from config.settings import settings
from src.core.exceptions import RegistryError
from src.core.models import (
    ChecklistDefinition,
    EntityProfile,
    ReferenceStandard,
)


class DeclarativeRegistry:
    """Loads and queries declarative YAML configurations for entities, checklists, and standards.

    Extensibility Guarantee:
      Adding a new entity, department, checklist template, or standard version only requires
      placing a valid YAML file into the corresponding data_definitions directory.
      Zero Python code changes are needed.
    """

    def __init__(self, definitions_dir: Optional[Path] = None):
        self.definitions_dir = Path(definitions_dir or settings.DEFINITIONS_DIR)
        self.entities: Dict[str, EntityProfile] = {}
        self.checklists: Dict[str, ChecklistDefinition] = {}
        self.standards: Dict[str, ReferenceStandard] = {}
        self.applicability_rules: List[Dict[str, Any]] = []
        self.reload()

    def reload(self) -> None:
        """Reloads all YAML configurations from the definitions directory."""
        if not self.definitions_dir.is_dir():
            logger.warning(f"Definitions directory does not exist: {self.definitions_dir}")
            return

        self._load_entities()
        self._load_checklists()
        self._load_standards()
        self._load_applicability_rules()
        logger.info(
            f"Registry loaded: {len(self.entities)} entities, "
            f"{len(self.checklists)} checklists, {len(self.standards)} standards, "
            f"{len(self.applicability_rules)} applicability rules."
        )

    def _load_entities(self) -> None:
        self.entities.clear()
        entities_dir = self.definitions_dir / "entities"
        if not entities_dir.is_dir():
            return

        for fn in sorted(os.listdir(entities_dir)):
            if fn.endswith((".yaml", ".yml")):
                p = entities_dir / fn
                try:
                    with open(p, "r", encoding="utf-8") as f:
                        data = yaml.safe_load(f)
                    profile = EntityProfile(**data)
                    self.entities[profile.entity_id] = profile
                except Exception as e:
                    logger.error(f"Failed to load entity YAML {fn}: {e}")
                    raise RegistryError(f"Error in entity config {fn}: {e}") from e

    def _load_checklists(self) -> None:
        self.checklists.clear()
        chk_dir = self.definitions_dir / "checklists"
        if not chk_dir.is_dir():
            return

        for fn in sorted(os.listdir(chk_dir)):
            if fn.endswith((".yaml", ".yml")):
                p = chk_dir / fn
                try:
                    with open(p, "r", encoding="utf-8") as f:
                        data = yaml.safe_load(f)
                    chk = ChecklistDefinition(**data)
                    self.checklists[chk.checklist_id] = chk
                except Exception as e:
                    logger.error(f"Failed to load checklist YAML {fn}: {e}")
                    raise RegistryError(f"Error in checklist config {fn}: {e}") from e

    def _load_standards(self) -> None:
        self.standards.clear()
        std_dir = self.definitions_dir / "standards"
        if not std_dir.is_dir():
            return

        for fn in sorted(os.listdir(std_dir)):
            if fn.endswith((".yaml", ".yml")):
                p = std_dir / fn
                try:
                    with open(p, "r", encoding="utf-8") as f:
                        data = yaml.safe_load(f)
                    std = ReferenceStandard(**data)
                    self.standards[std.standard_id] = std
                except Exception as e:
                    logger.error(f"Failed to load standard YAML {fn}: {e}")
                    raise RegistryError(f"Error in standard config {fn}: {e}") from e

    def _load_applicability_rules(self) -> None:
        self.applicability_rules.clear()
        rule_file = self.definitions_dir / "applicability_rules.yaml"
        if not rule_file.is_file():
            return

        try:
            with open(rule_file, "r", encoding="utf-8") as f:
                data = yaml.safe_load(f)
            self.applicability_rules = data.get("applicability_rules", [])
        except Exception as e:
            logger.error(f"Failed to load applicability rules YAML: {e}")
            raise RegistryError(f"Error in applicability_rules.yaml: {e}") from e

    # Public Query Interface
    def list_entities(self) -> List[EntityProfile]:
        return list(self.entities.values())

    def get_entity(self, entity_id: str) -> Optional[EntityProfile]:
        return self.entities.get(entity_id)

    def list_checklists(self) -> List[ChecklistDefinition]:
        return list(self.checklists.values())

    def get_checklist(self, checklist_id: str) -> Optional[ChecklistDefinition]:
        return self.checklists.get(checklist_id)

    def list_standards(self) -> List[ReferenceStandard]:
        return list(self.standards.values())

    def get_standard(self, standard_id: str) -> Optional[ReferenceStandard]:
        return self.standards.get(standard_id)

    def get_applicability_rules(self) -> List[Dict[str, Any]]:
        return self.applicability_rules


def _freeze_registry_value(value: Any) -> Any:
    """Recursively freezes parsed YAML containers so cached rules cannot be mutated."""
    if isinstance(value, Mapping):
        return MappingProxyType({k: _freeze_registry_value(v) for k, v in value.items()})
    if isinstance(value, Sequence) and not isinstance(value, (str, bytes, bytearray)):
        return tuple(_freeze_registry_value(item) for item in value)
    if isinstance(value, set):
        return frozenset(_freeze_registry_value(item) for item in value)
    return value


def freeze_applicability_rules(
    rules: Optional[Sequence[Mapping[str, Any]]],
) -> Tuple[Mapping[str, Any], ...]:
    """Builds a read-only nested snapshot of declarative applicability rules."""
    if not rules:
        return ()
    return tuple(_freeze_registry_value(rule) for rule in rules)


# Default singleton instance
registry = DeclarativeRegistry()
