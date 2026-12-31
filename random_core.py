"""Core pseudo-random integer generation."""
from __future__ import annotations
import random


def require_integer(name: str, value: object) -> int:
    if isinstance(value, bool) or not isinstance(value, int):
        raise TypeError(f"{name} must be an integer")
    return value


def validate_range(min_value: int, max_value: int) -> None:
    if min_value > max_value:
        raise ValueError("min_value must be less than or equal to max_value")


def generate_random_number(min_value: int = 1, max_value: int = 100,
                           seed: int | None = None) -> int:
    """Generate one inclusive-range integer; optional seed makes it reproducible."""
    min_value = require_integer("min_value", min_value)
    max_value = require_integer("max_value", max_value)
    if seed is not None:
        seed = require_integer("seed", seed)
    validate_range(min_value, max_value)
    return random.Random(seed).randint(min_value, max_value)
