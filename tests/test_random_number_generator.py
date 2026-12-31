import random
import pytest
from random_number_generator import generate_random_number


def test_result_is_within_inclusive_bounds():
    for seed in range(100):
        assert -5 <= generate_random_number(-5, 5, seed=seed) <= 5


def test_same_seed_is_reproducible():
    assert generate_random_number(1, 1000, seed=123) == generate_random_number(1, 1000, seed=123)


def test_equal_bounds():
    assert generate_random_number(7, 7, seed=1) == 7


@pytest.mark.parametrize(("minimum", "maximum"), [(2, 1), (10, -10)])
def test_reversed_bounds_raise_value_error(minimum, maximum):
    with pytest.raises(ValueError):
        generate_random_number(minimum, maximum)


@pytest.mark.parametrize("value", [1.5, "3", None, True, False])
def test_non_integer_bounds_are_rejected(value):
    with pytest.raises(TypeError):
        generate_random_number(value, 10)


@pytest.mark.parametrize("seed", [1.5, "seed", True])
def test_non_integer_seed_is_rejected(seed):
    with pytest.raises(TypeError):
        generate_random_number(1, 10, seed=seed)


def test_global_random_state_is_not_modified():
    random.seed(9876)
    expected = random.random()
    random.seed(9876)
    generate_random_number(1, 100, seed=42)
    assert random.random() == expected
