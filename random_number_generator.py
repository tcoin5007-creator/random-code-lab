"""Random Code Lab: reproducible, unique, secure and configurable integer generation."""
from __future__ import annotations
import argparse
import csv
import io
import json
import random
import secrets
from collections.abc import Iterable
from dataclasses import dataclass, replace
from pathlib import Path
from typing import Any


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


@dataclass(frozen=True)
class GeneratorConfig:
    min_value: int = 1
    max_value: int = 100
    count: int = 1
    seed: int | None = None
    unique: bool = False
    secure: bool = False
    output_format: str = "txt"

    def __post_init__(self) -> None:
        for name in ("min_value", "max_value", "count"):
            _require_integer(name, getattr(self, name))
        if self.seed is not None:
            _require_integer("seed", self.seed)
        _validate_range(self.min_value, self.max_value)
        if self.count < 1:
            raise ValueError("count must be at least 1")
        if not isinstance(self.unique, bool) or not isinstance(self.secure, bool):
            raise TypeError("unique and secure must be booleans")
        if self.output_format not in {"txt", "json", "csv"}:
            raise ValueError("output_format must be txt, json, or csv")
        if self.secure and self.seed is not None:
            raise ValueError("seed cannot be set in secure mode")
        if self.unique and self.count > self.max_value - self.min_value + 1:
            raise ValueError("count exceeds available unique values")


_CONFIG_KEYS = {"min_value", "max_value", "count", "seed", "unique", "secure", "output_format"}


def load_config(path: str | Path) -> GeneratorConfig:
    """Load and validate a JSON config; reject unknown keys and wrong root types."""
    with Path(path).open("r", encoding="utf-8") as file:
        data: Any = json.load(file)
    if not isinstance(data, dict):
        raise ValueError("configuration root must be a JSON object")
    unknown = set(data) - _CONFIG_KEYS
    if unknown:
        raise ValueError(f"unknown configuration keys: {', '.join(sorted(unknown))}")
    return GeneratorConfig(**data)


def main() -> int:
    parser = argparse.ArgumentParser(description="Generate random integers.")
    parser.add_argument("--config", help="JSON configuration file")
    parser.add_argument("--min", dest="min_value", type=int)
    parser.add_argument("--max", dest="max_value", type=int)
    parser.add_argument("--count", type=int)
    parser.add_argument("--seed", type=int)
    parser.add_argument("--unique", action="store_true", default=None)
    parser.add_argument("--secure", action="store_true", default=None)
    parser.add_argument("--format", dest="output_format", choices=("txt", "json", "csv"))
    parser.add_argument("--output-file", help="write result to this file instead of stdout")
    args = parser.parse_args()
    try:
        config = load_config(args.config) if args.config else GeneratorConfig()
        overrides = {
            key: value for key, value in {
                "min_value": args.min_value, "max_value": args.max_value,
                "count": args.count, "seed": args.seed, "unique": args.unique,
                "secure": args.secure, "output_format": args.output_format,
            }.items() if value is not None
        }
        config = replace(config, **overrides)
        if config.secure:
            values = generate_secure_numbers(
                config.count, config.min_value, config.max_value, config.unique
            )
        elif config.unique:
            values = sample_unique_numbers(
                config.count, config.min_value, config.max_value, config.seed
            )
        else:
            values = generate_random_numbers(
                config.count, config.min_value, config.max_value, config.seed
            )
        output = format_numbers(values, config.output_format)
        if args.output_file:
            Path(args.output_file).write_text(output + ("" if output.endswith("\n") else "\n"),
                                               encoding="utf-8")
        else:
            print(output)
    except (OSError, json.JSONDecodeError, TypeError, ValueError) as error:
        parser.error(str(error))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
