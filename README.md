# Random Code Lab

Python random integer generator. Python 3.10+.

## V2 — Unique sampling

Branch: `feature/v2-unique-sampling`

Includes the V1 single-value and batch APIs, plus:
- Sampling without replacement via `sample_unique_numbers(count, min_value, max_value, seed)`.
- Capacity validation: a unique request cannot exceed the number of integers in the inclusive range.
- CLI flag `--unique`.

## Usage

```bash
python random_number_generator.py --min 1 --max 49 --count 6 --seed 42
python random_number_generator.py --min 1 --max 49 --count 6 --unique
```

## Tests

```bash
python -m pip install -r requirements-dev.txt
python -m pytest -q
```
