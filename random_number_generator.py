"""Public API and backwards-compatible entry point for Random Code Lab."""
from batch_generator import generate_random_numbers
from config import GeneratorConfig, load_config
from exporters import format_numbers
from random_cli import main
from random_core import generate_random_number
from secure_generator import generate_secure_number, generate_secure_numbers
from unique_sampler import sample_unique_numbers

__all__ = [
    "generate_random_number", "generate_random_numbers", "sample_unique_numbers",
    "generate_secure_number", "generate_secure_numbers", "format_numbers",
    "GeneratorConfig", "load_config",
]

if __name__ == "__main__":
    raise SystemExit(main())
