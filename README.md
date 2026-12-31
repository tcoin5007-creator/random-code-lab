# Random Code Lab

A Python utility for generating random integers.

## V1 — Batch generation

Branch: `feature/v1-batch-generation`

### Features
- Inclusive minimum and maximum bounds.
- Optional integer seed for reproducible output.
- Batch generation through `generate_random_numbers(count, min_value, max_value, seed)`.
- Strict integer validation (booleans are rejected).
- Isolated random generator; global random state is not modified.
- Command-line support for `--min`, `--max`, `--seed`, and `--count`.

## Usage

```bash
python random_number_generator.py --min 1 --max 49 --count 6 --seed 42
```

## Tests

```bash
python -m pip install -r requirements-dev.txt
python -m pytest -q
```

Python 3.10+ is required.
