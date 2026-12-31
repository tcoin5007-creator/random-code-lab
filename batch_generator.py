"""Batch generation helpers built on the project's base generator."""
from __future__ import annotations

import random


def generate_random_numbers(
    count: int,
    min_value: int = 1,
    max_value: int = 100,
    seed: int | None = None,
) -> list[int]:
    """Generate count independent draws from an inclusive integer range."""
    for name, value in (("count", count), ("min_value", min_value), ("max_value", max_value)):
        if isinstance(value, bool) or not isinstance(value, int):
            raise TypeError(f"{name} must be an integer")
    if seed is not None and (isinstance(seed, bool) or not isinstance(seed, int)):
        raise TypeError("seed must be an integer or None")
    if count < 1:
        raise ValueError("count must be at least 1")
    if min_value > max_value:
        raise ValueError("min_value must be less than or equal to max_value")
    rng = random.Random(seed)
    return [rng.randint(min_value, max_value) for _ in range(count)]
