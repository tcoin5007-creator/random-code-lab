"""Generate random integers with optional reproducible seeding."""
from __future__ import annotations
import argparse
import random


def _require_integer(name: str, value: object) -> int:
    """Validate an integer argument, explicitly excluding bool."""
    if isinstance(value, bool) or not isinstance(value, int):
        raise TypeError(f"{name} must be an integer")
    return value


def generate_random_number(min_value: int = 1, max_value: int = 100, seed: int | None = None) -> int:
    """Return a random integer in the inclusive range [min_value, max_value]."""
    min_value = _require_integer("min_value", min_value)
    max_value = _require_integer("max_value", max_value)
    if seed is not None:
        seed = _require_integer("seed", seed)
    if min_value > max_value:
        raise ValueError("min_value must be less than or equal to max_value")
    return random.Random(seed).randint(min_value, max_value)


def main() -> int:
    parser = argparse.ArgumentParser(description="Generate random integers.")
    parser.add_argument("--min", dest="min_value", type=int, default=1)
    parser.add_argument("--max", dest="max_value", type=int, default=100)
    parser.add_argument("--seed", type=int, default=None)
    parser.add_argument("--count", type=int, default=1)
    args = parser.parse_args()
    if args.min_value > args.max_value:
        parser.error("--min must be less than or equal to --max")
    if args.count < 1:
        parser.error("--count must be at least 1")
    rng = random.Random(args.seed)
    for _ in range(args.count):
        print(rng.randint(args.min_value, args.max_value))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
