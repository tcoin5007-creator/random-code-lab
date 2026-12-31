# Random Code Lab

A small, tested Python utility for generating random integers.

## Features

- Inclusive minimum and maximum bounds.
- Optional seed for reproducible results.
- Strict input validation (booleans are not accepted as integers).
- Command-line interface.
- Automated tests with pytest.

## Requirements

- Python 3.10+
- No runtime third-party dependencies.

## Usage

Generate one random integer between 1 and 100:

```bash
python random_number_generator.py
```

Choose custom bounds:

```bash
python random_number_generator.py --min 10 --max 500
```

Use a seed to reproduce the same result:

```bash
python random_number_generator.py --min 1 --max 6 --seed 42
```

Generate multiple values:

```bash
python random_number_generator.py --min 1 --max 49 --count 6
```

## Use as a module

```python
from random_number_generator import generate_random_number

value = generate_random_number(1, 100, seed=42)
print(value)
```

The function uses an isolated `random.Random` instance. Supplying a seed does not modify Python's global random state.

## Run tests

```bash
python -m pip install -r requirements-dev.txt
python -m pytest -q
```

## Input rules

- `min_value` and `max_value` must be integers; booleans are rejected.
- `min_value` must be less than or equal to `max_value`.
- `seed` must be an integer or `None`.
- CLI `count` must be a positive integer.

## License

This project is provided under the MIT License. See [LICENSE](LICENSE).


## V1 — Batch generation

Branch: `feature/v1-batch-generation`

Adds `generate_random_numbers(count, min_value, max_value, seed)` for reproducible batch generation. Each draw is independent and values are sampled with replacement.
