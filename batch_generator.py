"""Batch pseudo-random integer generation."""
from __future__ import annotations
import random
from random_core import require_integer, validate_range


def generate_random_numbers(count: int, min_value: int = 1, max_value: int = 100,
                            seed: int | None = None) -> list[int]:
    """Generate count independent draws with replacement from an inclusive range."""
    count = require_integer("count", count)
    min_value = require_integer("min_value", min_value)
    max_value = require_integer("max_value", max_value)
    if seed is not None:
        seed = require_integer("seed", seed)
    if count < 1:
        raise ValueError("count must be at least 1")
    validate_range(min_value, max_value)
    rng = random.Random(seed)
    return [rng.randint(min_value, max_value) for _ in range(count)]
