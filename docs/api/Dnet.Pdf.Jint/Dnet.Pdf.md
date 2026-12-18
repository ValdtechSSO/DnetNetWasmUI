# Dnet.Pdf

Assembly `Dnet.Pdf.Jint`. [Index](../README.md)

## PdfFormInterpreter

```csharp
public static class PdfFormInterpreter
```

Interprets one authorized form action at a time in a fresh managed ECMAScript realm. Run only reviewed programs. Execution constraints do not replace process isolation.

- `public static void Step(PdfAcroFormScriptJob job, Func<string, string, string, bool> authorize, CancellationToken cancellation = null)`: Processes the current AcroForm request. The authorization callback receives exact source, field name and activity. Denial leaves the request pending.
- `public static void Step(PdfXfaScriptJob job, Func<string, string, string, bool> authorize, CancellationToken cancellation = null)`: Processes one XFA request or schedules its unresolved dependency. Authorize exact source, field path and activity on every step, including replays.
