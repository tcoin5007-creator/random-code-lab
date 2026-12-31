import pytest
from batch_generator import generate_random_numbers


def test_batch_count_and_bounds():
    values = generate_random_numbers(100, -3, 8, seed=4)
    assert len(values) == 100
    assert all(-3 <= value <= 8 for value in values)


def test_batch_is_reproducible():
    assert generate_random_numbers(20, 1, 50, 99) == generate_random_numbers(20, 1, 50, 99)


@pytest.mark.parametrize("count", [0, -1, True, 1.5])
def test_invalid_count(count):
    with pytest.raises((TypeError, ValueError)):
        generate_random_numbers(count)


def test_reversed_bounds_rejected():
    with pytest.raises(ValueError):
        generate_random_numbers(2, 9, 1)
