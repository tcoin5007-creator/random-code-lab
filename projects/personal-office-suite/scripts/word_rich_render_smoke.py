#!/usr/bin/env python3
"""Render a rich Word Engine fixture through LibreOffice and assert non-empty output."""

from __future__ import annotations

import argparse
import json
import shutil
import subprocess
import tempfile
from pathlib import Path

from PIL import Image, ImageStat


def run(command: list[str], timeout: int = 90) -> str:
    result = subprocess.run(
        command,
        capture_output=True,
        text=True,
        check=False,
        timeout=timeout,
    )
    output = result.stdout + result.stderr
    if result.returncode != 0:
        raise RuntimeError(
            f"Command failed ({result.returncode}): {' '.join(command)}\n{output}"
        )
    return output


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--docx", required=True, type=Path)
    parser.add_argument("--artifacts", required=True, type=Path)
    args = parser.parse_args()

    docx = args.docx.resolve()
    artifacts = args.artifacts.resolve()
    artifacts.mkdir(parents=True, exist_ok=True)

    if not docx.is_file() or docx.stat().st_size <= 0:
        raise FileNotFoundError(f"Rich DOCX fixture not found: {docx}")

    for tool in ("soffice", "pdfinfo", "pdftoppm"):
        if shutil.which(tool) is None:
            raise RuntimeError(f"Required renderer tool is missing: {tool}")

    with tempfile.TemporaryDirectory(prefix="pos-word-rich-render-") as temporary:
        work = Path(temporary)
        output_dir = work / "rendered"
        output_dir.mkdir()
        profile = work / "lo-profile"
        profile.mkdir()

        run([
            "soffice",
            f"-env:UserInstallation={profile.resolve().as_uri()}",
            "--headless",
            "--nologo",
            "--nodefault",
            "--nofirststartwizard",
            "--nolockcheck",
            "--convert-to",
            "pdf:writer_pdf_Export",
            "--outdir",
            str(output_dir),
            str(docx),
        ])

        pdf = output_dir / f"{docx.stem}.pdf"
        if not pdf.is_file():
            discovered = list(output_dir.glob("*.pdf"))
            if len(discovered) != 1:
                raise RuntimeError(f"LibreOffice did not emit exactly one PDF: {discovered}")
            pdf = discovered[0]

        info = run(["pdfinfo", str(pdf)])
        pages_line = next(
            (line for line in info.splitlines() if line.startswith("Pages:")),
            None,
        )
        if pages_line is None:
            raise RuntimeError("pdfinfo did not report a page count.")
        page_count = int(pages_line.split(":", 1)[1].strip())
        if page_count < 1 or page_count > 50:
            raise RuntimeError(f"Rich document rendered to an unexpected page count: {page_count}")

        image_prefix = work / "rich-page"
        run([
            "pdftoppm",
            "-f",
            "1",
            "-l",
            "1",
            "-r",
            "100",
            "-png",
            "-singlefile",
            str(pdf),
            str(image_prefix),
        ])
        page_image = image_prefix.with_suffix(".png")
        if not page_image.is_file():
            raise RuntimeError("Poppler did not create the first-page image.")

        with Image.open(page_image) as source:
            image = source.convert("RGB")
            if image.width < 400 or image.height < 400:
                raise RuntimeError(f"Rendered page dimensions are too small: {image.size}")
            means = ImageStat.Stat(image).mean
            non_white = sum(
                1
                for pixel in image.getdata()
                if min(pixel) < 245
            )
            if non_white < 100:
                raise RuntimeError("Rendered page appears blank.")

        pdf_copy = artifacts / "word-engine-rich-sample.pdf"
        image_copy = artifacts / "word-engine-rich-page-1.png"
        shutil.copy2(pdf, pdf_copy)
        shutil.copy2(page_image, image_copy)

        report = {
            "source_docx": docx.name,
            "pages": page_count,
            "first_page_width_px": image.width,
            "first_page_height_px": image.height,
            "mean_rgb": means,
            "non_white_pixels": non_white,
            "renderer": "LibreOffice Writer",
            "rasterizer": "Poppler pdftoppm",
            "result": "PASS",
        }
        (artifacts / "word-rich-render-smoke.json").write_text(
            json.dumps(report, indent=2) + "\n",
            encoding="utf-8",
        )
        print("PASS: rich DOCX rendered to a non-empty PDF page.")
        print(json.dumps(report, indent=2))

    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:
        print(f"Rich DOCX rendering smoke test failed: {exc}", file=__import__("sys").stderr)
        raise SystemExit(1)
