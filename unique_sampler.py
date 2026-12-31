"""Unique integer sampling without replacement."""
from __future__ import annotations
import random
from random_core import require_integer, validate_range


def sample_unique_numbers(count: int, min_value: int = 1, max_value: int = 100,
                          seed: int | None = None) -> list[int]:
    """Return count unique integers; fail if the range lacks enough values."""
    count = require_integer("count", count)
    min_value = require_integer("min_value", min_value)
    max_value = require_integer("max_value", max_value)
    if seed is not None:
        seed = require_integer("seed", seed)
    validate_range(min_value, max_value)
    population_size = max_value - min_value + 1
    if count < 1:
        raise ValueError("count must be at least 1")
    if count > population_size:
        raise ValueError("count exceeds the number of available unique values")
    return random.Random(seed).sample(range(min_value, max_value + 1), count)
