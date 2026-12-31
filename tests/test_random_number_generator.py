import random
import pytest
from random_number_generator import (
    generate_random_number, generate_random_numbers, sample_unique_numbers,
    generate_secure_number, generate_secure_numbers
)


def test_single_value_and_batch_are_in_range_and_reproducible():
    assert generate_random_number(1, 100, seed=42) == generate_random_number(1, 100, seed=42)
    values = generate_random_numbers(100, -3, 8, seed=7)
    assert values == generate_random_numbers(100, -3, 8, seed=7)
    assert len(values) == 100 and all(-3 <= x <= 8 for x in values)


def test_unique_sampling_is_distinct_and_reproducible():
    values = sample_unique_numbers(30, 1, 40, seed=17)
    assert len(values) == len(set(values)) == 30
    assert values == sample_unique_numbers(30, 1, 40, seed=17)


def test_unique_sampling_rejects_insufficient_capacity():
    with pytest.raises(ValueError):
        sample_unique_numbers(4, 1, 3)


def test_secure_single_and_batch_respect_bounds():
    assert generate_secure_number(7, 7) == 7
    values = generate_secure_numbers(100, 2, 9)
    assert len(values) == 100 and all(2 <= x <= 9 for x in values)


def test_secure_unique_mode():
    values = generate_secure_numbers(20, 1, 30, unique=True)
    assert len(values) == len(set(values)) == 20


def test_secure_unique_capacity_is_validated():
    with pytest.raises(ValueError):
        generate_secure_numbers(5, 1, 4, unique=True)


@pytest.mark.parametrize("bad_count", [0, -1])
def test_non_positive_count_rejected(bad_count):
    with pytest.raises(ValueError):
        generate_random_numbers(bad_count)


def test_bool_is_not_an_integer():
    with pytest.raises(TypeError):
        generate_random_number(True, 10)


def test_global_random_state_is_not_modified():
    random.seed(9876)
    expected = random.random()
    random.seed(9876)
    generate_random_number(1, 100, seed=42)
    assert random.random() == expected
