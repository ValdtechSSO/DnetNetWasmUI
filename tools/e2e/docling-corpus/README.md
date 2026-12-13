# Local comparison with Python Docling

Use a fresh output directory for each run. The two optional scripts require Python 3.12 and the packages installed by Docling 2.158.0. Python is only a development reference. The PDF reference uses NativePdfFormatOption, which reads digital text without OCR or layout models.

From the repository root with the reference environment activated, run

```sh
out=$(mktemp -d)
corpus=tools/e2e/docling-corpus
python "$corpus/mixed.py" "$out/mixed"
python "$corpus/compare.py" "$out/reference" docs "$corpus/samples" "$out/mixed"
dotnet run --project "$corpus" -c Release -- --emit-markdown "$out/candidate" docs "$corpus/samples" "$out/mixed"
python "$corpus/compare.py" "$out/reference" --candidate "$out/candidate"
dotnet run --project "$corpus" -c Release -- --read-json "$out/reference/json"
```

The generated cases exercise four languages and variable table, paragraph and slide counts. They share templates. Use trusted public fixtures only. Both directories contain extracted text and a JSON subdirectory, keyed by input SHA-256 and extension. Generated Office ZIP timestamps may change between runs, so use the same inputs for both converters. Without `--emit-markdown` the C# runner keeps its usual digest-only output.

The scorer compares unique reference inputs. It reports exact Markdown equality after trimming outer whitespace and normalizing line endings. Word counts use Unicode NFC, case folding and repeated word occurrences. Precision divides the intersection by the candidate count, recall by the reference count. These metrics ignore word order and geometry. Inspect the ten lowest-scoring pairs by digest. The Python scorer also validates each candidate JSON against the Docling model. The last command imports the Python models into C# and exercises extended JSON round trips. Missing candidates, invalid models and conversion errors fail the run. Fixed Markdown expectations and extended JSON round trips are checked separately by the C# runner.
