# Research Source Register

This register distinguishes authoritative public specifications from product descriptions and direct behavioral evidence.

## A. Microsoft product and platform documentation

| ID | Source | Use in this project | Boundary |
|---|---|---|---|
| MS-APP-001 | [Office applications service description](https://learn.microsoft.com/en-us/office365/servicedescriptions/office-applications-service-description/office-applications) | Identifies Microsoft application families and broad product roles | Product/service description; not a complete behavioral specification |
| MS-ADDIN-001 | [Office Add-ins platform overview](https://learn.microsoft.com/en-us/office/dev/add-ins/overview/office-add-ins) | Public add-in architecture, extension points, cross-platform support and host interaction model | Add-in APIs are not equivalent to reproducing the entire Office host |
| MS-ADDIN-002 | [Office JavaScript API overview](https://learn.microsoft.com/en-us/office/dev/add-ins/develop/understand-the-javascript-api-for-office) | Application-specific and common API concepts; requirement-set model | API availability varies by host/version/platform |
| MS-ADDIN-003 | [Office Add-in availability](https://learn.microsoft.com/en-us/office/dev/add-ins/overview/office-add-in-availability) | Platform and requirement-set compatibility matrix | Re-check before each release |
| MS-OOXML-001 | [Open XML SDK overview](https://learn.microsoft.com/en-us/office/open-xml/about-the-open-xml-sdk) | Package structure and programmatic OOXML processing | SDK behavior is not proof of full Office application fidelity |
| MS-OOXML-002 | [Open XML SDK documentation](https://learn.microsoft.com/en-us/office/open-xml) | Schema-aware package manipulation and format references | Use alongside ECMA-376 / ISO/IEC 29500 text and conformance rules |
| MS-GRAPH-001 | [Working with files in Microsoft Graph](https://learn.microsoft.com/en-us/onedrive/developer/rest-api/getting-started/?view=odsp-graph-online) | Optional OneDrive/SharePoint file connector design | Requires app permissions, consent, quotas and API-version review |

## B. REA

| ID | Source | Use in this project | Boundary |
|---|---|---|---|
| REA-001 | [REA repository](https://github.com/morluto/rea) | Upstream project, release and license reference | Do not assume a locally running REA service exists |
| REA-002 | [Primary skill](https://github.com/morluto/rea/blob/main/.agents/skills/reverse-engineer-anything/SKILL.md) | Target routing, evidence discipline, investigation and recovery | Use only the tool paths actually advertised by the connected REA installation |
| REA-003 | [Native and artifacts guide](https://github.com/morluto/rea/blob/main/.agents/skills/reverse-engineer-anything/references/native-and-artifacts.md) | Native binaries, package inventory and managed artifacts | Apply only to the identified artifact type |
| REA-004 | [JavaScript applications guide](https://github.com/morluto/rea/blob/main/.agents/skills/reverse-engineer-anything/references/javascript-applications.md) | JavaScript/Electron packages, module graphs and tracing | Do not assume Office desktop apps are Electron |
| REA-005 | [Runtime observation guide](https://github.com/morluto/rea/blob/main/.agents/skills/reverse-engineer-anything/references/runtime-observation.md) | Browser, Electron and native runtime observation | Requires authorized runtime access and bounded actions |
| REA-006 | [Evidence workflows guide](https://github.com/morluto/rea/blob/main/.agents/skills/reverse-engineer-anything/references/evidence-workflows.md) | Evidence retention, paging, comparisons and limitations | Retain evidence IDs and source identity |
| REA-007 | [Agent environments guide](https://github.com/morluto/rea/blob/main/.agents/skills/reverse-engineer-anything/references/environments.md) | Reproducible browser/desktop task environments | Only where a task environment is actually needed |

## C. Standards and engineering references

| ID | Standard | Planned application |
|---|---|---|
| STD-001 | ISO/IEC 25010 | Quality attributes and acceptance criteria |
| STD-002 | ISO/IEC/IEEE 12207 | Lifecycle governance and traceability |
| STD-003 | ISO/IEC/IEEE 29119 | Test design, execution and reporting |
| STD-004 | ISO/IEC 27001 | Security management controls and risk treatment |
| STD-005 | OWASP ASVS | Application-security verification |
| STD-006 | WCAG 2.2 | Accessibility target |
| STD-007 | ECMA-376 / ISO/IEC 29500 | Office Open XML format baseline |
| STD-008 | OASIS OpenDocument Format (ODF) | Open document interchange baseline |
| STD-009 | OpenAPI 3.1 | HTTP API contract baseline |
| STD-010 | MCP specification | Agent tool/resource contract baseline |

## D. Source precedence

When sources disagree, resolve the conflict in this order, while documenting version differences:

1. Published international/file-format specifications and official API contracts.
2. Official, version-specific Microsoft documentation.
3. Authorized observation of the exact product build and platform.
4. Reproducible differential tests against that declared reference build.
5. Secondary articles, community reports and inferred behavior.

A product marketing page is not sufficient evidence for an implementation detail. A single REA trace is not sufficient evidence for universal behavior across all Office versions.
