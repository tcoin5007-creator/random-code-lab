"""Cryptographically secure integer generation."""
from __future__ import annotations
import secrets
from random_core import require_integer, validate_range


def generate_secure_number(min_value: int = 1, max_value: int = 100) -> int:
    """Generate one integer using the operating-system-backed secrets source."""
    min_value = require_integer("min_value", min_value)
    max_value = require_integer("max_value", max_value)
    validate_range(min_value, max_value)
    return secrets.randbelow(max_value - min_value + 1) + min_value


def generate_secure_numbers(count: int, min_value: int = 1, max_value: int = 100,
                            unique: bool = False) -> list[int]:
    """Generate secure values, optionally without replacement."""
    count = require_integer("count", count)
    min_value = require_integer("min_value", min_value)
    max_value = require_integer("max_value", max_value)
    if not isinstance(unique, bool):
        raise TypeError("unique must be a boolean")
    if count < 1:
        raise ValueError("count must be at least 1")
    validate_range(min_value, max_value)
    size = max_value - min_value + 1
    if unique:
        if count > size:
            raise ValueError("count exceeds the number of unique values in the range")
        return secrets.SystemRandom().sample(range(min_value, max_value + 1), count)
    return [generate_secure_number(min_value, max_value) for _ in range(count)]
