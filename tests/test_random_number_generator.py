import random
import pytest
from random_number_generator import (
    generate_random_number, generate_random_numbers, sample_unique_numbers
)


def test_single_value_is_within_inclusive_bounds():
    for seed in range(100):
        assert -5 <= generate_random_number(-5, 5, seed=seed) <= 5


def test_single_value_seed_is_reproducible():
    assert generate_random_number(1, 100, seed=42) == generate_random_number(1, 100, seed=42)


def test_batch_size_bounds_and_reproducibility():
    first = generate_random_numbers(100, -3, 8, seed=7)
    assert first == generate_random_numbers(100, -3, 8, seed=7)
    assert len(first) == 100 and all(-3 <= x <= 8 for x in first)


def test_unique_sampling_returns_distinct_values():
    values = sample_unique_numbers(30, 1, 40, seed=17)
    assert len(values) == 30
    assert len(set(values)) == 30
    assert all(1 <= x <= 40 for x in values)


def test_unique_sampling_is_reproducible():
    assert sample_unique_numbers(8, 1, 20, seed=9) == sample_unique_numbers(8, 1, 20, seed=9)


@pytest.mark.parametrize("count", [0, -1])
def test_non_positive_counts_rejected(count):
    with pytest.raises(ValueError):
        generate_random_numbers(count)


def test_unique_count_cannot_exceed_range():
    with pytest.raises(ValueError):
        sample_unique_numbers(4, 1, 3)


def test_bool_is_not_accepted_as_integer():
    with pytest.raises(TypeError):
        generate_random_numbers(True)


def test_reversed_bounds_are_rejected():
    with pytest.raises(ValueError):
        generate_random_numbers(2, 9, 1)


def test_global_random_state_is_not_modified():
    random.seed(9876)
    expected = random.random()
    random.seed(9876)
    generate_random_number(1, 100, seed=42)
    assert random.random() == expected
