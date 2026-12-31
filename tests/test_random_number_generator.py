import json
import random
import pytest
from random_number_generator import (
    generate_random_number, generate_random_numbers, sample_unique_numbers,
    generate_secure_number, generate_secure_numbers, format_numbers
)


def test_seeded_generation_is_reproducible_and_bounded():
    assert generate_random_number(1, 100, seed=42) == generate_random_number(1, 100, seed=42)
    values = generate_random_numbers(100, -3, 8, seed=7)
    assert values == generate_random_numbers(100, -3, 8, seed=7)
    assert len(values) == 100 and all(-3 <= x <= 8 for x in values)


def test_unique_sampling_is_distinct_and_reproducible():
    values = sample_unique_numbers(30, 1, 40, seed=17)
    assert len(values) == len(set(values)) == 30
    assert values == sample_unique_numbers(30, 1, 40, seed=17)


def test_secure_generation_respects_bounds_and_unique_mode():
    assert generate_secure_number(7, 7) == 7
    assert all(2 <= x <= 9 for x in generate_secure_numbers(50, 2, 9))
    values = generate_secure_numbers(20, 1, 30, unique=True)
    assert len(values) == len(set(values)) == 20


def test_txt_json_and_csv_serialization():
    assert format_numbers([2, 4, 6], "txt") == "2\n4\n6"
    assert json.loads(format_numbers([2, 4], "json")) == [2, 4]
    assert format_numbers([2, 4], "csv") == "value\r\n2\r\n4"


def test_export_rejects_invalid_values_and_format():
    with pytest.raises(TypeError):
        format_numbers([1, True])
    with pytest.raises(ValueError):
        format_numbers([1], "xml")


def test_unique_capacity_validation():
    with pytest.raises(ValueError):
        sample_unique_numbers(4, 1, 3)


def test_global_random_state_is_not_modified():
    random.seed(9876)
    expected = random.random()
    random.seed(9876)
    generate_random_number(1, 100, seed=42)
    assert random.random() == expected
