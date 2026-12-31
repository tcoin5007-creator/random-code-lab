import pytest
from secure_generator import generate_secure_number, generate_secure_numbers


def test_secure_single_and_batch_bounds():
    assert generate_secure_number(7, 7) == 7
    values = generate_secure_numbers(100, 2, 9)
    assert len(values) == 100 and all(2 <= x <= 9 for x in values)


def test_secure_unique_sampling():
    values = generate_secure_numbers(20, 1, 30, unique=True)
    assert len(values) == len(set(values)) == 20


def test_secure_unique_capacity():
    with pytest.raises(ValueError):
        generate_secure_numbers(5, 1, 4, unique=True)


def test_secure_rejects_boolean_bounds():
    with pytest.raises(TypeError):
        generate_secure_number(True, 5)
