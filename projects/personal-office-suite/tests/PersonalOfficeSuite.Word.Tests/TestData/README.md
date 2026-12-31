# Word Engine Visual Fixture

The visual regression oracle is generated independently by `scripts/word_visual_regression.py` using python-docx. It uses the same declared text, page geometry, font family, font sizes, line spacing and paragraph spacing as the stable Word Engine visual sample.

Both the independently generated oracle and the .NET-generated DOCX are rendered by the same LibreOffice process family in the same CI job, converted to page images with Poppler, and compared with a bounded pixel-difference threshold.

This is a regression guard for the first controlled document layout only. It does not prove that arbitrary Word documents render identically to Microsoft Word, nor does it establish broad DOCX compatibility.
