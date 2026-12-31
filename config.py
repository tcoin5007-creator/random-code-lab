"""Validated JSON configuration for Random Code Lab."""
from __future__ import annotations
import json
from dataclasses import dataclass
from pathlib import Path
from typing import Any
from random_core import require_integer, validate_range


@dataclass(frozen=True)
class GeneratorConfig:
    min_value: int = 1
    max_value: int = 100
    count: int = 1
    seed: int | None = None
    unique: bool = False
    secure: bool = False
    output_format: str = "txt"

    def __post_init__(self) -> None:
        for name in ("min_value", "max_value", "count"):
            require_integer(name, getattr(self, name))
        if self.seed is not None:
            require_integer("seed", self.seed)
        validate_range(self.min_value, self.max_value)
        if self.count < 1:
            raise ValueError("count must be at least 1")
        if not isinstance(self.unique, bool) or not isinstance(self.secure, bool):
            raise TypeError("unique and secure must be booleans")
        if self.output_format not in {"txt", "json", "csv"}:
            raise ValueError("output_format must be txt, json, or csv")
        if self.secure and self.seed is not None:
            raise ValueError("seed cannot be used in secure mode")
        if self.unique and self.count > self.max_value - self.min_value + 1:
            raise ValueError("count exceeds available unique values")


_ALLOWED_KEYS = {"min_value", "max_value", "count", "seed", "unique", "secure", "output_format"}


def load_config(path: str | Path) -> GeneratorConfig:
    """Load a JSON object, rejecting unknown keys and invalid field values."""
    with Path(path).open("r", encoding="utf-8") as file:
        data: Any = json.load(file)
    if not isinstance(data, dict):
        raise ValueError("configuration root must be a JSON object")
    unknown = set(data) - _ALLOWED_KEYS
    if unknown:
        raise ValueError(f"unknown configuration keys: {', '.join(sorted(unknown))}")
    return GeneratorConfig(**data)
