# Dnet.Pdf

Assembly `Dnet.Pdf.Jint`. [Index](../README.md)

## PdfFormInterpreter

```csharp
public static class PdfFormInterpreter
```

Interprets one authorized form action or document sequence in a fresh managed ECMAScript realm. Run only reviewed programs. Execution constraints do not replace process isolation.

- `public static void Step(PdfAcroFormScriptJob job, Func<string, string, string, bool> authorize, CancellationToken cancellation = null)`: Processes the current AcroForm request. The authorization callback receives exact source, field name and activity. Denial leaves the request pending.
- `public static void Step(PdfAcrobatJob job, Func<string, string, string, bool> authorize, IReadOnlyDictionary<string, PdfAcrobatOperation> trustedFunctions = null, CancellationToken cancellation = null)`: Evaluates a reviewed document action or one complete sequence. Named scripts and events in a sequence share a temporary realm. Bind only application-selected helper names. No operation is performed until the host separately authorizes the proposals with Execute.
- `public static void Step(PdfXfaScriptJob job, Func<string, string, string, bool> authorize, CancellationToken cancellation = null)`: Processes one XFA request or schedules its unresolved dependency. Authorize exact source, field path and activity on every step, including replays.
