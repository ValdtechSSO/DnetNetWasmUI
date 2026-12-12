# Protected PDF fixtures

`annotated.pdf` is the synthetic one-page sales report from the Docling corpus with an added text annotation. The annotation exercises string decoding separately from page content. The passwords below are public test values. These files contain no customer data.

The derivatives were produced with [qpdf](https://qpdf.readthedocs.io/en/stable/encryption.html) 12.4.2. The tests read the committed files directly. The commands below reproduce the cases in a fresh directory containing a copy of `annotated.pdf`. Random salts and initialization vectors make the binary output vary. The legacy options are solely for compatibility tests.

```sh
qpdf --object-streams=generate --encrypt 'café' manager 256 -- annotated.pdf aes256.pdf
qpdf --linearize --encrypt report manager 256 -- annotated.pdf linearized.pdf
qpdf --encrypt report manager 256 --force-R5 -- annotated.pdf aes256-r5.pdf
qpdf --encrypt report manager 256 --extract=n -- annotated.pdf restricted.pdf
qpdf --encrypt '' manager 256 -- annotated.pdf open.pdf
qpdf --encrypt report manager 128 --use-aes=y --cleartext-metadata -- annotated.pdf aes128.pdf
qpdf --encrypt 'año€' manager 128 --use-aes=y -- annotated.pdf latin.pdf
qpdf --allow-weak-crypto --encrypt report manager 128 --use-aes=n -- annotated.pdf legacy128.pdf
qpdf --allow-weak-crypto --encrypt report manager 40 -- annotated.pdf legacy40.pdf
```
