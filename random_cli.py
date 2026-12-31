"""Command-line interface for Random Code Lab."""
from __future__ import annotations
import argparse
import json
from dataclasses import replace
from pathlib import Path
from batch_generator import generate_random_numbers
from config import GeneratorConfig, load_config
from exporters import format_numbers
from secure_generator import generate_secure_numbers
from unique_sampler import sample_unique_numbers


def main() -> int:
    parser = argparse.ArgumentParser(description="Generate random integers.")
    parser.add_argument("--config", help="Path to a JSON configuration file")
    parser.add_argument("--min", dest="min_value", type=int)
    parser.add_argument("--max", dest="max_value", type=int)
    parser.add_argument("--count", type=int)
    parser.add_argument("--seed", type=int)
    parser.add_argument("--unique", action="store_true", default=None)
    parser.add_argument("--secure", action="store_true", default=None)
    parser.add_argument("--format", dest="output_format", choices=("txt", "json", "csv"))
    parser.add_argument("--output-file", help="Write output to a file instead of stdout")
    args = parser.parse_args()
    try:
        config = load_config(args.config) if args.config else GeneratorConfig()
        overrides = {
            key: value for key, value in {
                "min_value": args.min_value, "max_value": args.max_value,
                "count": args.count, "seed": args.seed, "unique": args.unique,
                "secure": args.secure, "output_format": args.output_format,
            }.items() if value is not None
        }
        config = replace(config, **overrides)
        if config.secure:
            values = generate_secure_numbers(config.count, config.min_value,
                                             config.max_value, config.unique)
        elif config.unique:
            values = sample_unique_numbers(config.count, config.min_value,
                                           config.max_value, config.seed)
        else:
            values = generate_random_numbers(config.count, config.min_value,
                                             config.max_value, config.seed)
        output = format_numbers(values, config.output_format)
        if args.output_file:
            Path(args.output_file).write_text(output + ("" if output.endswith("\n") else "\n"),
                                               encoding="utf-8")
        else:
            print(output)
    except (OSError, json.JSONDecodeError, TypeError, ValueError) as error:
        parser.error(str(error))
    return 0
