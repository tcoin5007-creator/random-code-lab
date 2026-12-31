"""Utilities for generating reproducible random integers.

This module is intended for general-purpose randomness, not cryptography.
"""
from __future__ import annotations

import random
from typing import TypeAlias

Seed: TypeAlias = int | float | str | bytes | bytearray | None


def _validate_integer(name: str, value: object) -> None:
    """Reject non-integers, including bool (a subclass of int)."""
    if isinstance(value, bool) or not isinstance(value, int):
        raise TypeError(f"{name} must be an integer, not {type(value).__name__}")


def _validate_bounds(minimum: int, maximum: int) -> None:
    _validate_integer("minimum", minimum)
    _validate_integer("maximum", maximum)
    if minimum > maximum:
        raise ValueError("minimum must be less than or equal to maximum")


def generate_random_integer(
    minimum: int,
    maximum: int,
    *,
    seed: Seed = None,
) -> int:
    """Return one pseudorandom integer in the inclusive [minimum, maximum] range.

    Passing the same seed and arguments produces the same result. A local
    Random instance is used so the module does not alter global random state.
    """
    _validate_bounds(minimum, maximum)
    return random.Random(seed).randint(minimum, maximum)


def generate_random_integers(
    minimum: int,
    maximum: int,
    *,
    count: int,
    seed: Seed = None,
) -> list[int]:
    """Return count pseudorandom integers in the inclusive bounds.

    A single local generator is used for the sequence. count=0 returns an
    empty list. Negative counts and boolean counts are rejected.
    """
    _validate_bounds(minimum, maximum)
    _validate_integer("count", count)
    if count < 0:
        raise ValueError("count must be greater than or equal to zero")

    generator = random.Random(seed)
    return [generator.randint(minimum, maximum) for _ in range(count)]
