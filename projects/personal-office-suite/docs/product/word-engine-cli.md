# Word Engine CLI

The first Word Engine slice is available both as a .NET class library and as a local command-line application named `pos-word`.

## Build and publish

From the repository root:

```bash
dotnet restore projects/personal-office-suite/src/PersonalOfficeSuite.Word.Cli/PersonalOfficeSuite.Word.Cli.csproj
dotnet build projects/personal-office-suite/src/PersonalOfficeSuite.Word.Cli/PersonalOfficeSuite.Word.Cli.csproj -c Release
dotnet publish projects/personal-office-suite/src/PersonalOfficeSuite.Word.Cli/PersonalOfficeSuite.Word.Cli.csproj -c Release -r win-x64 --self-contained false
```

For Linux use `-r linux-x64`; for ARM64 hosts use the appropriate runtime identifier. A self-contained deployment may use `--self-contained true` and `/p:PublishSingleFile=true` after platform testing. The CLI targets .NET 10.

## Create

Create a JSON file such as:

```json
{
  "title": "Quarterly report",
  "paragraphs": [
    { "text": "Executive summary" },
    { "text": "Revenue increased during the quarter.", "bold": true },
    { "text": "The first DOCX slice preserves paragraphs and selected formatting." }
  ]
}
```

Run:

```bash
pos-word create report.json output.docx
```

To explicitly replace an existing destination:

```bash
pos-word create report.json output.docx --overwrite
```

## Read, append and validate

```bash
pos-word read output.docx
pos-word append output.docx "Reviewed by the operations team." --italic
pos-word validate output.docx
```

Read prints document paragraphs as JSON. Validate runs the Open XML SDK validator and returns a non-zero exit code when validation errors exist. Definition JSON is limited to 16 MiB, has a maximum nesting depth of 32, and rejects unknown properties so spelling mistakes do not silently disappear.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Operation succeeded |
| 2 | Invalid arguments or unknown command |
| 3 | DOCX operation rejected by Word Engine validation |
| 4 | Invalid JSON document definition |
| 5 | File I/O failure |
| 6 | Permission/access failure |
| 7 | Open XML validation found errors |

## Automation

The CLI returns deterministic exit codes and can be called by PowerShell, Bash, Task Scheduler or cron. Cron deployments should use absolute paths, a controlled working directory, least-privilege service account, bounded job timeouts and application-level logs. Do not pass private document content through command-line arguments on shared systems because process listings may expose it; for sensitive content prefer definition files with restrictive filesystem permissions.

## Safety boundary

- Only `.docx` is accepted.
- No macro execution or automatic external-link retrieval occurs.
- No arbitrary server-side path is exposed through an HTTP endpoint.
- The CLI runs under the current OS user's filesystem permissions.
