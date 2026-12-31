# Random Code Lab

A modular Python 3.10+ utility for pseudo-random and cryptographically secure integer generation.

## Consolidated release

The five feature branches have been consolidated into `main`. The public API remains available from `random_number_generator.py`; implementation is separated into focused modules.

### Features
- Single integer generation with inclusive bounds and reproducible seeds.
- Batch generation with replacement.
- Unique sampling without replacement, with range-capacity validation.
- Cryptographically secure generation via Python's `secrets` module.
- TXT, JSON and CSV serialization.
- Validated JSON configuration and command-line overrides.
- Optional output-file writing.
- Automated pytest suite and GitHub Actions CI across Python 3.10–3.13.

## Requirements

- Python 3.10+
- No runtime third-party dependencies.
- pytest for development/testing.

## Quick start

```bash
python random_number_generator.py --min 1 --max 49 --count 6 --unique --format json
python random_number_generator.py --count 20 --secure --format csv --output-file results.csv
python random_number_generator.py --config config.example.json
```

CLI arguments override values loaded from the JSON configuration. Secure mode cannot be combined with a deterministic seed.

## Python API

```python
from random_number_generator import (
    generate_random_number,
    generate_random_numbers,
    sample_unique_numbers,
    generate_secure_numbers,
)

single = generate_random_number(1, 100, seed=42)
batch = generate_random_numbers(10, 1, 100, seed=42)
unique = sample_unique_numbers(6, 1, 49, seed=42)
secure = generate_secure_numbers(16, 0, 9999)
```

## Test

```bash
python -m pip install -r requirements-dev.txt
python -m pytest -q
```

GitHub Actions runs the test suite for Python 3.10, 3.11, 3.12 and 3.13 on pushes and pull requests targeting `main`.

## Module map

| Module | Responsibility |
|---|---|
| `random_core.py` | Base validation and seeded single-value generation |
| `batch_generator.py` | Batch generation with replacement |
| `unique_sampler.py` | Sampling without replacement |
| `secure_generator.py` | Cryptographically secure generation |
| `exporters.py` | TXT, JSON and CSV serialization |
| `config.py` | Validated configuration model and JSON loading |
| `random_cli.py` | Command-line orchestration |
| `random_number_generator.py` | Stable public API and executable entry point |

## Security note

Python's `random` module is intended for simulation and general-purpose randomness, not secrets. Use secure mode for security-sensitive random values. Secure mode intentionally does not accept a seed.
