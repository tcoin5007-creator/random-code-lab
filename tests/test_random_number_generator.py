import random

import pytest

from random_number_generator import (
    generate_random_integer,
    generate_random_integers,
)


def test_single_value_is_within_inclusive_bounds():
    for _ in range(500):
        value = generate_random_integer(-3, 7)
        assert -3 <= value <= 7


def test_single_value_is_reproducible_with_seed():
    assert generate_random_integer(1, 100, seed=42) == generate_random_integer(
        1, 100, seed=42
    )


def test_equal_bounds_return_that_bound():
    assert generate_random_integer(5, 5) == 5


def test_sequence_is_reproducible_with_seed():
    first = generate_random_integers(10, 20, count=25, seed="repeatable")
    second = generate_random_integers(10, 20, count=25, seed="repeatable")
    assert first == second
    assert all(10 <= value <= 20 for value in first)


def test_zero_count_returns_empty_list():
    assert generate_random_integers(1, 10, count=0, seed=1) == []


@pytest.mark.parametrize(("minimum", "maximum"), [(2, 1), (10, -10)])
def test_reversed_bounds_raise_value_error(minimum, maximum):
    with pytest.raises(ValueError, match="minimum"):
        generate_random_integer(minimum, maximum)


@pytest.mark.parametrize("value", [1.5, "1", None, True, False])
def test_non_integer_bounds_raise_type_error(value):
    with pytest.raises(TypeError):
        generate_random_integer(value, 10)


@pytest.mark.parametrize("count", [-1, 1.2, "3", True])
def test_invalid_count_is_rejected(count):
    with pytest.raises((TypeError, ValueError)):
        generate_random_integers(1, 10, count=count)


def test_does_not_change_global_random_state():
    random.seed(1234)
    expected_next = random.random()

    random.seed(1234)
    generate_random_integer(1, 10, seed=99)
    actual_next = random.random()

    assert actual_next == expected_next
