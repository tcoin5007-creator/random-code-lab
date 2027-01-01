# PowerPoint Engine — first native PPTX slice

## Status

**Lifecycle:** PARTIAL. The code is on PR #24 and must pass the exact current-head workflows before promotion. It is not a complete PowerPoint application and does not claim Microsoft PowerPoint compatibility.

**Implementation:** `src/PersonalOfficeSuite.PowerPoint/PowerPointPresentationService.cs`  
**Acceptance tests:** `tests/PersonalOfficeSuite.PowerPoint.Tests/Program.cs`  
**Workflow:** `.github/workflows/personal-office-suite-powerpoint.yml`

## Delivered capability

The bounded service creates a new PresentationML package and supports the following controlled lifecycle:

- Create a presentation with a title and one or more slides.
- Create a 16:9 slide canvas with a PresentationML slide master, blank slide layout, theme and relationships.
- Write slide title and body text as native DrawingML text shapes.
- Close, reopen and inspect presentation metadata, slide order and text paragraphs.
- Append a slide to an existing presentation created by this service.
- Remove a selected slide while retaining at least one slide.
- Validate the package with OpenXmlValidator before promotion.
- Apply package-size, expanded-size, entry-count, compression-ratio, path-traversal and symbolic-link ZIP-entry limits.
- Stage mutations in a same-directory temporary file and replace the original only after validation succeeds.

## Acceptance coverage

The executable acceptance suite covers:

1. Create a two-slide presentation and reopen it.
2. Round-trip presentation title, slide order, slide titles and body text.
3. Validate the newly generated package with OpenXmlValidator.
4. Append a third slide and verify ordering.
5. Remove an interior slide and verify the remaining order.
6. Remove a slide when two slides remain and retain one slide.
7. Reject removing the only remaining slide.
8. Reject negative and out-of-range slide indexes.
9. Reject a no-overwrite create when the destination exists.
10. Reject empty presentations and blank slide titles.
11. Compare file hashes to verify rejected mutations do not replace the source bytes.

The test harness is an executable contract suite, not a substitute for external reference-application interoperability or rendered-output comparison.

## Explicitly not supported in this slice

- Opening and editing arbitrary third-party PPTX documents with a general preservation guarantee.
- Shapes beyond the service's fixed title/body text shapes; free-form geometry, grouping, SmartArt and diagrams.
- Tables, images, audio/video, OLE/embedded objects and linked content.
- Editable charts or embedded Excel workbooks.
- User-defined slide masters, layouts, themes, placeholders, sections and layout editor.
- Notes, handouts, comments, review, co-authoring and presenter view.
- Transitions, animations, timing, motion paths and triggers.
- PDF/video/image export, print rendering and visual compatibility comparisons.
- PPT, PPTM, POTX, POTM, ODP or legacy PowerPoint conversion.
- Application UI, keyboard editing, undo/redo, accessibility and localization.

## Format and compatibility boundary

The implementation targets PresentationML, DrawingML and OPC package relationships through DocumentFormat.OpenXml 3.5.1. OpenXmlValidator success establishes schema validation for the generated package under the tested SDK profile only. It does not establish that Microsoft PowerPoint or LibreOffice renders every package identically, nor does it establish broad support for arbitrary imported packages.

Any future edit/open path must add preservation fixtures for unknown parts and relationships, external references, custom XML, media, notes, charts, signatures, embedded objects and markup-compatibility extensions. Unsupported content must be retained or explicitly reported before a lossy save.

## Next PowerPoint delivery gates

- Add external LibreOffice Impress open/render smoke tests and artifact inspection.
- Add editable shape/text models and slide geometry/formatting contracts.
- Add images/media with content validation, relationship lifecycle and alt-text requirements.
- Add reusable layouts, placeholders, master/theme inheritance and presentation metadata.
- Add tables and native charts with round-trip relationship validation.
- Add notes, comments, transitions and animations as separate feature slices.
- Add import/edit/save/reopen tests against synthetic fixtures created by independent office implementations.
- Add a versioned reference-application compatibility matrix and visual regression artifacts.
- Add PowerPoint API/UI integration only after domain and file contracts stabilize.

The PowerPoint engine remains `partial` until its entire feature catalog and release gates have evidence. This slice is a verified foundation, not a finished replacement application.
