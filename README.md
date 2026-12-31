# Random Code Lab

Python 3.10+ random integer generator.

## V4 — Export formats

Branch: `feature/v4-export-formats`

Includes V1 batch generation, V2 unique sampling and V3 cryptographic mode. Adds:
- `format_numbers(values, output_format)` for TXT, JSON and CSV.
- CLI `--format txt|json|csv`.
- Strict output-value validation.

## Examples

```bash
python random_number_generator.py --count 6 --min 1 --max 49 --unique --format json
python random_number_generator.py --count 10 --secure --format csv
```

Use `--secure` for cryptographically strong random values. Secure mode cannot be combined with `--seed`.
Run tests with `python -m pytest -q`.
