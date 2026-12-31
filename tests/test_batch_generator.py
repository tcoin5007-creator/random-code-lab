import pytest
from batch_generator import generate_random_numbers


def test_batch_size_bounds_and_reproducibility():
    values = generate_random_numbers(100, -3, 8, seed=4)
    assert len(values) == 100
    assert all(-3 <= x <= 8 for x in values)
    assert values == generate_random_numbers(100, -3, 8, seed=4)


@pytest.mark.parametrize("count", [0, -1])
def test_invalid_count(count):
    with pytest.raises(ValueError):
        generate_random_numbers(count)


def test_boolean_count_rejected():
    with pytest.raises(TypeError):
        generate_random_numbers(True)


def test_reversed_range_rejected():
    with pytest.raises(ValueError):
        generate_random_numbers(2, 10, 1)
