# Random Code Lab

Python 3.10+ random integer generator.

## V3 — Cryptographic mode

Branch: `feature/v3-cryptographic-mode`

Includes V1 batch generation and V2 unique sampling. Adds:
- `generate_secure_number` and `generate_secure_numbers`.
- Uses Python `secrets`, backed by the operating-system cryptographic random source.
- Secure unique sampling without replacement.
- CLI `--secure`; secure mode and deterministic `--seed` are mutually exclusive.

## Usage

```bash
python random_number_generator.py --count 10 --min 1 --max 100 --secure
python random_number_generator.py --count 6 --min 1 --max 49 --unique --secure
```

Do not use the non-cryptographic `random` mode for passwords, authentication tokens, or security-sensitive secrets.
Run tests with `python -m pytest -q`.
