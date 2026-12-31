import json
import pytest
from config import GeneratorConfig, load_config


def test_default_config():
    assert GeneratorConfig().count == 1


def test_load_config(tmp_path):
    path = tmp_path / "config.json"
    path.write_text(json.dumps({"min_value": 5, "max_value": 9, "count": 3}), encoding="utf-8")
    config = load_config(path)
    assert (config.min_value, config.max_value, config.count) == (5, 9, 3)


def test_unknown_keys_rejected(tmp_path):
    path = tmp_path / "config.json"
    path.write_text('{"unexpected": true}', encoding="utf-8")
    with pytest.raises(ValueError):
        load_config(path)


def test_secure_seed_conflict_and_unique_capacity():
    with pytest.raises(ValueError):
        GeneratorConfig(secure=True, seed=4)
    with pytest.raises(ValueError):
        GeneratorConfig(min_value=1, max_value=2, count=3, unique=True)
