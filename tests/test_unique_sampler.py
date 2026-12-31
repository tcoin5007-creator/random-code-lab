import pytest
from unique_sampler import sample_unique_numbers


def test_unique_sample_count_bounds_and_seed():
    values = sample_unique_numbers(30, 1, 40, seed=12)
    assert len(values) == len(set(values)) == 30
    assert all(1 <= x <= 40 for x in values)
    assert values == sample_unique_numbers(30, 1, 40, seed=12)


def test_capacity_validation():
    with pytest.raises(ValueError):
        sample_unique_numbers(4, 1, 3)


def test_invalid_count():
    with pytest.raises(ValueError):
        sample_unique_numbers(0)
