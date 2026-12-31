"""TXT, JSON and CSV serialization for generated integers."""
from __future__ import annotations
import csv
import io
import json
from collections.abc import Iterable
from random_core import require_integer


def format_numbers(values: Iterable[int], output_format: str = "txt") -> str:
    """Serialize integer values to newline text, JSON array, or one-column CSV."""
    numbers = list(values)
    for value in numbers:
        require_integer("each value", value)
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
    raise ValueError("output_format must be one of: txt, json, csv")
