#!/usr/bin/env python3
"""Compare an independently authored DOCX oracle with the Word Engine output."""

from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

from docx import Document
from docx.shared import Inches, Pt
from PIL import Image, ImageChops, ImageStat

FONT = "Arial"
EXPECTED_TEXT = [
    "Personal Office Suite",
    "Word Engine DOCX round-trip fixture.",
    "This document verifies text, styles, page layout and package preservation.",
]
MAX_MEAN_ABSOLUTE_ERROR = 0.90
MAX_CHANGED_PIXEL_RATIO = 0.007
PIXEL_DIFFERENCE_THRESHOLD = 12


def run(command: list[str], *, timeout: int = 60, env: dict[str, str] | None = None) -> str:
    result = subprocess.run(
        command,
        check=False,
        capture_output=True,
        text=True,
        timeout=timeout,
        env=env,
    )
    if result.returncode != 0:
        raise RuntimeError(
            f"Command failed ({result.returncode}): {' '.join(command)}\n"
            f"stdout:\n{result.stdout}\nstderr:\n{result.stderr}"
        )
    return result.stdout + result.stderr


def create_reference_docx(path: Path) -> None:
    document = Document()
    section = document.sections[0]
    section.page_width = Inches(8.5)
    section.page_height = Inches(11)
    section.top_margin = Inches(1)
    section.bottom_margin = Inches(1)
    section.left_margin = Inches(1)
    section.right_margin = Inches(1)
    section.header_distance = Inches(0.5)
    section.footer_distance = Inches(0.5)

    normal = document.styles["Normal"]
    normal.font.name = FONT
    normal.font.size = Pt(11)
    normal.paragraph_format.space_after = Pt(8)
    normal.paragraph_format.line_spacing = 1.15

    title = document.add_paragraph()
    title.paragraph_format.space_after = Pt(12)
    title_run = title.add_run(EXPECTED_TEXT[0])
    title_run.bold = True
    title_run.font.name = FONT
    title_run.font.size = Pt(16)

    for text in EXPECTED_TEXT[1:]:
        paragraph = document.add_paragraph()
        paragraph.paragraph_format.space_after = Pt(8)
        paragraph.paragraph_format.line_spacing = 1.15
        run_obj = paragraph.add_run(text)
        run_obj.font.name = FONT
        run_obj.font.size = Pt(11)

    document.save(path)


def render_docx(docx_path: Path, render_directory: Path, label: str) -> Path:
    render_directory.mkdir(parents=True, exist_ok=True)
    profile = render_directory.parent / f"lo-profile-{label}"
    profile.mkdir(parents=True, exist_ok=True)
    profile_uri = profile.resolve().as_uri()
    env = os.environ.copy()

    conversion_output = run(
        [
            "soffice",
            f"-env:UserInstallation={profile_uri}",
            "--headless",
            "--nologo",
            "--nodefault",
            "--nofirststartwizard",
            "--nolockcheck",
            "--convert-to",
            "pdf:writer_pdf_Export",
            "--outdir",
            str(render_directory),
            str(docx_path.resolve()),
        ],
        timeout=90,
        env=env,
    )

    pdf_path = render_directory / f"{docx_path.stem}.pdf"
    if not pdf_path.is_file():
        discovered_pdfs = sorted(render_directory.rglob("*.pdf"))
        if len(discovered_pdfs) == 1:
            pdf_path = discovered_pdfs[0]
        else:
            raise RuntimeError(
                f"LibreOffice did not create the expected PDF: {pdf_path}. "
                f"Discovered PDFs: {[str(item) for item in discovered_pdfs]}. "
                f"Conversion output: {conversion_output}"
            )

    info = run(["pdfinfo", str(pdf_path)])
    page_match = re.search(r"^Pages:\s+(\d+)\s*$", info, re.MULTILINE)
    if page_match is None or int(page_match.group(1)) != 1:
        raise RuntimeError(f"Visual fixture must render to exactly one page. pdfinfo output:\n{info}")

    image_prefix = render_directory / label
    run(
        [
            "pdftoppm",
            "-f",
            "1",
            "-l",
            "1",
            "-r",
            "110",
            "-png",
            "-singlefile",
            str(pdf_path),
            str(image_prefix),
        ]
    )
    image_path = image_prefix.with_suffix(".png")
    if not image_path.is_file():
        raise RuntimeError(f"Poppler did not create the expected page image: {image_path}")
    return image_path


def compare_images(reference_path: Path, actual_path: Path) -> dict[str, float | int]:
    with Image.open(reference_path) as reference_source, Image.open(actual_path) as actual_source:
        reference = reference_source.convert("RGB")
        actual = actual_source.convert("RGB")

    if reference.size != actual.size:
        raise RuntimeError(
            f"Rendered page dimensions differ: reference={reference.size}, actual={actual.size}"
        )

    difference = ImageChops.difference(reference, actual)
    mean_absolute_error = sum(ImageStat.Stat(difference).mean) / 3
    diff_pixels = difference.convert("L").point(
        lambda value: 255 if value > PIXEL_DIFFERENCE_THRESHOLD else 0
    )
    changed_pixels = sum(1 for value in diff_pixels.get_flattened_data() if value > 0)
    total_pixels = reference.width * reference.height
    changed_pixel_ratio = changed_pixels / total_pixels

    reference_ink = reference.convert("L").point(lambda value: 255 if value < 240 else 0)
    actual_ink = actual.convert("L").point(lambda value: 255 if value < 240 else 0)
    reference_bbox = reference_ink.getbbox()
    actual_bbox = actual_ink.getbbox()
    if reference_bbox is None or actual_bbox is None:
        raise RuntimeError("Reference and actual pages must both contain visible content.")

    bbox_edge_delta = max(
        abs(reference_bbox[index] - actual_bbox[index])
        for index in range(4)
    )

    return {
        "width": reference.width,
        "height": reference.height,
        "mean_absolute_error": mean_absolute_error,
        "changed_pixel_ratio": changed_pixel_ratio,
        "reference_content_bbox": list(reference_bbox),
        "actual_content_bbox": list(actual_bbox),
        "content_bbox_max_edge_delta_px": bbox_edge_delta,
    }


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--actual-docx", required=True, type=Path)
    parser.add_argument("--artifacts", required=True, type=Path)
    args = parser.parse_args()

    actual_docx = args.actual_docx.resolve()
    artifacts = args.artifacts.resolve()
    artifacts.mkdir(parents=True, exist_ok=True)

    if not actual_docx.is_file():
        raise FileNotFoundError(f"Word Engine visual sample does not exist: {actual_docx}")

    required_tools = ("soffice", "pdfinfo", "pdftoppm")
    missing = [tool for tool in required_tools if shutil.which(tool) is None]
    if missing:
        raise RuntimeError("Missing visual regression dependencies: " + ", ".join(missing))

    reference_docx = artifacts / "independent-reference.docx"
    create_reference_docx(reference_docx)

    with tempfile.TemporaryDirectory(prefix="pos-word-visual-") as temporary:
        work = Path(temporary)
        reference_image = render_docx(reference_docx, work / "reference", "reference")
        actual_image = render_docx(actual_docx, work / "actual", "actual")

        reference_copy = artifacts / "reference-page.png"
        actual_copy = artifacts / "actual-page.png"
        shutil.copy2(reference_image, reference_copy)
        shutil.copy2(actual_image, actual_copy)

        metrics = compare_images(reference_image, actual_image)
        metrics["max_mean_absolute_error"] = MAX_MEAN_ABSOLUTE_ERROR
        metrics["max_changed_pixel_ratio"] = MAX_CHANGED_PIXEL_RATIO
        metrics["max_content_bbox_edge_delta_px"] = 4

        (artifacts / "visual-regression.json").write_text(
            json.dumps(metrics, indent=2) + "\n",
            encoding="utf-8",
        )

        if metrics["mean_absolute_error"] > MAX_MEAN_ABSOLUTE_ERROR:
            raise RuntimeError(f"Visual MAE is above threshold: {metrics}")
        if metrics["changed_pixel_ratio"] > MAX_CHANGED_PIXEL_RATIO:
            raise RuntimeError(f"Visual changed-pixel ratio is above threshold: {metrics}")
        if metrics["content_bbox_max_edge_delta_px"] > 4:
            raise RuntimeError(f"Rendered content geometry moved beyond four pixels: {metrics}")

    print("PASS: LibreOffice rendered DOCX visual regression.")
    print(json.dumps(metrics, indent=2))
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exception:
        print(f"Visual regression failed: {exception}", file=sys.stderr)
        raise SystemExit(1)
