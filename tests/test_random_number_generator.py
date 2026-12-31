import random
import pytest
from random_number_generator import generate_random_number


def test_inclusive_bounds_and_equal_bounds():
    assert generate_random_number(7, 7, seed=3) == 7
    assert all(-5 <= generate_random_number(-5, 5, seed=i) <= 5 for i in range(100))


def test_seed_reproducibility():
    assert generate_random_number(1, 100, 42) == generate_random_number(1, 100, 42)


@pytest.mark.parametrize("value", [1.2, "3", None, True, False])
def test_invalid_integer_input(value):
    with pytest.raises(TypeError):
        generate_random_number(value, 10)


def test_reversed_range_rejected():
    with pytest.raises(ValueError):
        generate_random_number(9, 1)


def test_global_random_state_unchanged():
    random.seed(1234)
    expected = random.random()
    random.seed(1234)
    generate_random_number(1, 99, seed=42)
    assert random.random() == expected
