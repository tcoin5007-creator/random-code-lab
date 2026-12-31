"""Random integer generation utilities (V2: batch + unique sampling)."""
from __future__ import annotations
import argparse
import random


def _require_integer(name: str, value: object) -> int:
    if isinstance(value, bool) or not isinstance(value, int):
        raise TypeError(f"{name} must be an integer")
    return value


def _validate_range(min_value: int, max_value: int) -> None:
    if min_value > max_value:
        raise ValueError("min_value must be less than or equal to max_value")


def generate_random_number(min_value: int = 1, max_value: int = 100,
                           seed: int | None = None) -> int:
    min_value = _require_integer("min_value", min_value)
    max_value = _require_integer("max_value", max_value)
    if seed is not None:
        seed = _require_integer("seed", seed)
    _validate_range(min_value, max_value)
    return random.Random(seed).randint(min_value, max_value)


def generate_random_numbers(count: int, min_value: int = 1, max_value: int = 100,
                            seed: int | None = None) -> list[int]:
    """Generate independent draws with replacement."""
    count = _require_integer("count", count)
    min_value = _require_integer("min_value", min_value)
    max_value = _require_integer("max_value", max_value)
    if seed is not None:
        seed = _require_integer("seed", seed)
    if count < 1:
        raise ValueError("count must be at least 1")
    _validate_range(min_value, max_value)
    rng = random.Random(seed)
    return [rng.randint(min_value, max_value) for _ in range(count)]


def sample_unique_numbers(count: int, min_value: int = 1, max_value: int = 100,
                          seed: int | None = None) -> list[int]:
    """Sample without replacement; every returned integer is unique."""
    count = _require_integer("count", count)
    min_value = _require_integer("min_value", min_value)
    max_value = _require_integer("max_value", max_value)
    if seed is not None:
        seed = _require_integer("seed", seed)
    _validate_range(min_value, max_value)
    population_size = max_value - min_value + 1
    if count < 1:
        raise ValueError("count must be at least 1")
    if count > population_size:
        raise ValueError("count exceeds the number of unique values in the range")
    return random.Random(seed).sample(range(min_value, max_value + 1), count)


def main() -> int:
    parser = argparse.ArgumentParser(description="Generate random integers.")
    parser.add_argument("--min", dest="min_value", type=int, default=1)
    parser.add_argument("--max", dest="max_value", type=int, default=100)
    parser.add_argument("--seed", type=int, default=None)
    parser.add_argument("--count", type=int, default=1)
    parser.add_argument("--unique", action="store_true", help="sample without replacement")
    args = parser.parse_args()
    try:
        if args.unique:
            values = sample_unique_numbers(args.count, args.min_value, args.max_value, args.seed)
        else:
            values = generate_random_numbers(args.count, args.min_value, args.max_value, args.seed)
    except (TypeError, ValueError) as error:
        parser.error(str(error))
    for value in values:
        print(value)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
