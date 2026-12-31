import pytest
from unique_sampler import sample_unique_numbers


def test_unique_sample_has_requested_size_and_no_duplicates():
    values = sample_unique_numbers(30, 1, 40, seed=12)
    assert len(values) == 30
    assert len(set(values)) == 30
    assert all(1 <= value <= 40 for value in values)


def test_unique_sample_is_reproducible():
    assert sample_unique_numbers(5, 1, 20, seed=5) == sample_unique_numbers(5, 1, 20, seed=5)


def test_request_larger_than_population_fails():
    with pytest.raises(ValueError):
        sample_unique_numbers(4, 1, 3)


def test_unique_sample_rejects_invalid_count():
    with pytest.raises(ValueError):
        sample_unique_numbers(0)
