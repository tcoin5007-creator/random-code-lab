# Random Code Lab

A Python 3.10+ random integer generation project.

## V5 — Configurable CLI

Branch: `feature/v5-configurable-cli`

Includes all previous features:
- Reproducible single and batch generation.
- Unique sampling without replacement.
- Cryptographically secure generation via `secrets`.
- TXT, JSON and CSV output.
- Validated JSON configuration and command-line overrides.
- Optional output file.

## CLI examples

```bash
python random_number_generator.py --count 6 --min 1 --max 49 --unique --format json
python random_number_generator.py --count 20 --secure --format csv --output-file results.csv
python random_number_generator.py --config config.json
```

Example `config.json`:

```json
{
  "min_value": 1,
  "max_value": 49,
  "count": 6,
  "seed": 42,
  "unique": true,
  "secure": false,
  "output_format": "json"
}
```

CLI arguments override corresponding configuration values. Unknown config keys are rejected. Secure mode and deterministic seed are mutually exclusive.

## Tests

```bash
python -m pip install -r requirements-dev.txt
python -m pytest -q
```
