import json
import random
import pytest
from random_number_generator import (
    generate_random_number, generate_random_numbers, sample_unique_numbers,
    generate_secure_number, generate_secure_numbers, format_numbers,
    GeneratorConfig, load_config
)


def test_seeded_single_and_batch_generation():
    assert generate_random_number(1, 100, seed=42) == generate_random_number(1, 100, seed=42)
    values = generate_random_numbers(100, -3, 8, seed=7)
    assert values == generate_random_numbers(100, -3, 8, seed=7)
    assert len(values) == 100 and all(-3 <= x <= 8 for x in values)


def test_unique_sampling():
    values = sample_unique_numbers(30, 1, 40, seed=17)
    assert len(values) == len(set(values)) == 30
    with pytest.raises(ValueError):
        sample_unique_numbers(4, 1, 3)


def test_secure_generation():
    assert generate_secure_number(7, 7) == 7
    assert all(2 <= x <= 9 for x in generate_secure_numbers(50, 2, 9))
    values = generate_secure_numbers(20, 1, 30, unique=True)
    assert len(values) == len(set(values)) == 20


def test_export_formats():
    assert format_numbers([2, 4], "txt") == "2\n4"
    assert json.loads(format_numbers([2, 4], "json")) == [2, 4]
    assert format_numbers([2, 4], "csv") == "value\r\n2\r\n4"
    with pytest.raises(ValueError):
        format_numbers([1], "xml")


def test_config_defaults_and_valid_load(tmp_path):
    assert GeneratorConfig().count == 1
    config_path = tmp_path / "config.json"
    config_path.write_text(json.dumps({"min_value": 4, "max_value": 9, "count": 3}), encoding="utf-8")
    config = load_config(config_path)
    assert (config.min_value, config.max_value, config.count) == (4, 9, 3)


def test_config_rejects_unknown_keys(tmp_path):
    config_path = tmp_path / "bad.json"
    config_path.write_text('{"extra": 1}', encoding="utf-8")
    with pytest.raises(ValueError):
        load_config(config_path)


def test_secure_mode_rejects_seed():
    with pytest.raises(ValueError):
        GeneratorConfig(secure=True, seed=10)


def test_unique_config_checks_capacity():
    with pytest.raises(ValueError):
        GeneratorConfig(min_value=1, max_value=2, count=3, unique=True)


def test_bool_is_not_accepted_as_integer():
    with pytest.raises(TypeError):
        generate_random_number(True, 10)


def test_global_random_state_is_not_modified():
    random.seed(9876)
    expected = random.random()
    random.seed(9876)
    generate_random_number(1, 100, seed=42)
    assert random.random() == expected
