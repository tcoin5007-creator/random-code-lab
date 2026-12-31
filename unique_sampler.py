"""Sampling unique integers without replacement."""
from __future__ import annotations

import random


def sample_unique_numbers(
    count: int,
    min_value: int = 1,
    max_value: int = 100,
    seed: int | None = None,
) -> list[int]:
    """Return count unique integers from the inclusive range."""
    for name, value in (("count", count), ("min_value", min_value), ("max_value", max_value)):
        if isinstance(value, bool) or not isinstance(value, int):
            raise TypeError(f"{name} must be an integer")
    if seed is not None and (isinstance(seed, bool) or not isinstance(seed, int)):
        raise TypeError("seed must be an integer or None")
    if min_value > max_value:
        raise ValueError("min_value must be less than or equal to max_value")
    population_size = max_value - min_value + 1
    if count < 1:
        raise ValueError("count must be at least 1")
    if count > population_size:
        raise ValueError("count cannot exceed the number of available unique values")
    return random.Random(seed).sample(range(min_value, max_value + 1), count)
