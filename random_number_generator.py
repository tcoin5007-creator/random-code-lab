"""Random integer generation utilities (V4: secure modes and export formats)."""
from __future__ import annotations
import argparse
import csv
import io
import json
import random
import secrets
from collections.abc import Iterable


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
    count = _require_integer("count", count)
    min_value = _require_integer("min_value", min_value)
    max_value = _require_integer("max_value", max_value)
    if seed is not None:
        seed = _require_integer("seed", seed)
    _validate_range(min_value, max_value)
    size = max_value - min_value + 1
    if count < 1:
        raise ValueError("count must be at least 1")
    if count > size:
        raise ValueError("count exceeds the number of unique values in the range")
    return random.Random(seed).sample(range(min_value, max_value + 1), count)


def generate_secure_number(min_value: int = 1, max_value: int = 100) -> int:
    min_value = _require_integer("min_value", min_value)
    max_value = _require_integer("max_value", max_value)
    _validate_range(min_value, max_value)
    return secrets.randbelow(max_value - min_value + 1) + min_value


def generate_secure_numbers(count: int, min_value: int = 1, max_value: int = 100,
                            unique: bool = False) -> list[int]:
    count = _require_integer("count", count)
    min_value = _require_integer("min_value", min_value)
    max_value = _require_integer("max_value", max_value)
    if not isinstance(unique, bool):
        raise TypeError("unique must be a boolean")
    if count < 1:
        raise ValueError("count must be at least 1")
    _validate_range(min_value, max_value)
    size = max_value - min_value + 1
    if unique:
        if count > size:
            raise ValueError("count exceeds the number of unique values in the range")
        return secrets.SystemRandom().sample(range(min_value, max_value + 1), count)
    return [generate_secure_number(min_value, max_value) for _ in range(count)]


def format_numbers(values: Iterable[int], output_format: str = "txt") -> str:
    """Serialize integers as newline-delimited TXT, JSON array, or one-column CSV."""
    numbers = list(values)
    for value in numbers:
        _require_integer("each value", value)
    if not isinstance(output_format, str):
        raise TypeError("output_format must be a string")
    normalized = output_format.lower()
    if normalized == "txt":
        return "\n".join(str(value) for value in numbers)
    if normalized == "json":
        return json.dumps(numbers)
    if normalized == "csv":
        buffer = io.StringIO(newline="")
        writer = csv.writer(buffer)
        writer.writerow(["value"])
        writer.writerows((value,) for value in numbers)
        return buffer.getvalue().rstrip("\r\n")
    raise ValueError("output_format must be txt, json, or csv")


def main() -> int:
    parser = argparse.ArgumentParser(description="Generate random integers.")
    parser.add_argument("--min", dest="min_value", type=int, default=1)
    parser.add_argument("--max", dest="max_value", type=int, default=100)
    parser.add_argument("--seed", type=int, default=None)
    parser.add_argument("--count", type=int, default=1)
    parser.add_argument("--unique", action="store_true")
    parser.add_argument("--secure", action="store_true")
    parser.add_argument("--format", choices=("txt", "json", "csv"), default="txt")
    args = parser.parse_args()
    if args.secure and args.seed is not None:
        parser.error("--seed cannot be used with --secure")
    try:
        if args.secure:
            values = generate_secure_numbers(args.count, args.min_value, args.max_value, args.unique)
        elif args.unique:
            values = sample_unique_numbers(args.count, args.min_value, args.max_value, args.seed)
        else:
            values = generate_random_numbers(args.count, args.min_value, args.max_value, args.seed)
        print(format_numbers(values, args.format))
    except (TypeError, ValueError) as error:
        parser.error(str(error))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
