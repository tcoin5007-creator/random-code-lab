# PowerPoint Engine — Native PPTX First Slice

**Feature groups:** PPT-001, PPT-002, PPT-003, PPT-012 (bounded subset only)  
**Implementation branch:** `pos/powerpoint-engine-initial`  
**Lifecycle:** IMPLEMENTED pending exact-head CI and independent review  
**Format library:** DocumentFormat.OpenXml 3.5.1  
**Target framework:** .NET 10

## Purpose

This first PowerPoint tranche establishes an independently usable native PresentationML package path. It is a text-only document-engine slice, not a full slide editor and not a claim of Microsoft PowerPoint feature or rendering parity.

## Public contracts

- `PowerPointPresentationDefinition`: presentation title and ordered slide definitions.
- `PowerPointSlideDefinition`: non-empty slide title and up to six body paragraphs.
- `PowerPointPresentationInfo`: package title, slide count, dimensions and ordered slide inventory.
- `PowerPointPresentationService.Create`: create an editable native `.pptx` package.
- `PowerPointPresentationService.ReadPresentation`: read title, slide order, slide titles and body text.
- `PowerPointPresentationService.AddSlide`: append a text-only slide through a temporary package copy.
- `PowerPointPresentationService.ValidatePackage`: return Open XML SDK validation errors for the package.

## Current acceptance profile

- Native OPC/PresentationML package with presentation, slide, slide-layout, slide-master and theme parts.
- 16:9 presentation canvas (9,144,000 × 5,143,500 EMUs).
- Ordered, editable slide titles and body paragraphs.
- Create requires at least one slide; this profile caps presentations at 1,000 slides.
- A slide title is required and capped at 1,000 characters.
- A slide may contain zero to six body paragraphs; each body paragraph is capped at 20,000 characters.
- Combined presentation text is capped at 1,000,000 characters.
- Input package size is capped at 64 MiB, expanded ZIP payload at 256 MiB, and ZIP entry count at 4,096.
- ZIP entries with traversal, duplicate names, unsafe absolute paths or an excessive compression ratio are rejected.
- Mutations use a same-directory temporary copy; the original is replaced only after package validation and reopen checks succeed.
- A rejected input or mutation must leave the original bytes unchanged.
- Unknown custom XML parts are included in preservation regression coverage for the supported AddSlide path.

## Test profile

The executable acceptance test project covers:
1. create/reopen, 16:9 dimensions, slide order and body text;
2. add slide and preserve unrelated custom XML payload and relationship ID;
3. OpenXmlValidator on the generated fixture;
4. reject accidental overwrite and preserve destination bytes;
5. reject invalid text and preserve source bytes;
6. reject malformed package data and unsupported/out-of-range inputs;
7. reject ZIP path traversal and preserve source bytes.

The dedicated GitHub Actions workflow builds with warnings-as-errors, runs the contract checks and the PPTX acceptance executable, and uploads the generated fixture as evidence. The workflow result for the exact branch head is the verification gate; source creation alone is not proof of a successful build.

## Explicitly unsupported in this tranche

- Existing arbitrary PPTX semantic editing beyond the documented package inspection and safe AddSlide profile.
- Sections, custom masters/layouts/placeholders, slide duplication/reordering/deletion and master editing.
- Rich text runs, bullets, multilevel numbering, tables, shapes beyond the generated text boxes, grouping, z-order, rotation and editable diagrams.
- Native charts or embedded workbook relationships.
- Image, audio, video, cropping, compression, poster frames and OLE/embedded objects.
- Transitions, animations, triggers, timing, motion paths and slide-show sequencing.
- Speaker notes, presenter view, rehearsal timing, comments and review workflows.
- Accessibility validation, captions, alt-text authoring, reading-order editor and contrast checker.
- PDF/image/video rendering, export, printing, ODP/PPTM/POTX/POTM and legacy PPT conversion.
- A graphical slide editor, undo/redo, keyboard workflows or accessibility UI.

No PowerPoint version compatibility or visual rendering parity is claimed. A schema-valid package and a successful round-trip test do not prove that every desktop renderer will display the document identically. Rendering fixtures against explicitly named Office/LibreOffice versions will be required before any visual compatibility claim.

## Next engineering increments

1. Extend slide mutation safely: list, delete, duplicate, reorder and copy slides with relationship graph tests.
2. Add typed rich-text/run and paragraph contracts, bullets, indentation, language and RTL.
3. Add geometry-based shapes, text boxes, grouping and deterministic z-order.
4. Add images and native tables with media safety, alt text and package-preservation fixtures.
5. Add native charts and data links with source workbook contracts.
6. Add notes, speaker workflow, comments, transitions and animation as separately versioned feature slices.
7. Add independent renderer tests, export fidelity reporting, keyboard/accessibility UI and cross-platform installer validation.
