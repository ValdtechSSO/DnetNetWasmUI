# Publishing the packages to NuGet.org

[publish-nuget.yml](../.github/workflows/publish-nuget.yml) publishes nine packages at the shared
`DnetNetWasmVersion` from `Directory.Build.props`. The UI packages are `Dnet.NetWasm`, `Dnet.NetWasm.Themes`
and `Dnet.NetWasm.ImageEditor`. The [PDF dependency graph](pdf/production.md) adds `Dnet.Image`,
`Dnet.Image.ColorManagement`, `Dnet.Docling`, `Dnet.Docling.Rendering`, `Dnet.Pdf` and `Dnet.Pdf.Rendering`. It is the same
flow as Dnet.Blazor's ([DnetBlazor/docs/nuget-publishing.md](https://github.com/ValdtechSSO/DnetBlazor/blob/main/docs/nuget-publishing.md)):

1. A `vX.Y.Z` tag starts it. The tag must equal `DnetNetWasmVersion`, or the run stops before building anything.
2. The whole CI ([build-test.yml](../.github/workflows/build-test.yml), called as a reusable workflow) runs: checks, build,
   unit tests, the packages and the Minimal budget, reproducible packs, the external consumer and the browser tests.
3. Only if it passes, the `publish` job, in the `nuget` environment, downloads the tested archives from the same run, verifies SHA-256 digests, checks their version and
   contents, keeps them as a workflow artifact for 90 days, pushes them (and their `.snupkg` symbols) to NuGet.org and attaches
   the `.nupkg` files to a GitHub release (a prerelease when the version has a `-label`).

Authentication uses [NuGet.org Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing): GitHub issues
a short-lived OIDC token and NuGet.org exchanges it for an API key valid for one hour. No API key is stored in the repository.

## Standalone Dnet.Image release

Select the release branch in **Publish NuGet packages**, enable only `image_only` and enter the
`DnetNetWasmVersion` from `Directory.Build.props`, including any prerelease suffix. For example,
to publish the first preview from main, run

```bash
gh workflow run publish-nuget.yml --ref main -f image_only=true -f version=0.1.0-preview.1
```

After the full CI passes, the job downloads the tested packages from that same run. It validates
the [twelve image packages](../tools/check-image-licenses.py), including their licences, symbols
and dependency versions, before signing in to NuGet.org. It pushes the core first and the eleven
extensions in dependency order. A retry skips versions already published. This option leaves the
UI, editor and Docling packages untouched and creates no Git tag or GitHub release.

To check the release list locally after `tools/check-package.sh`, run
`python3 tools/check-image-licenses.py artifacts/packages --image-release-list artifacts/image-packages.txt`.
Use `Dnet.Image.Gpu` for NetWasm and `Dnet.Image.Gpu.Native` for native .NET applications.

## Local Docling candidate

Run `tools/check-docling-package.sh --version 0.1.0` to validate a specific stable version locally. The script compares the package contents and symbols across two builds, checks the exact version and runs a separate consumer from the local feed. It writes the resulting files to `artifacts/packages`. The shared version, release tags and registry stay unchanged.

## Standalone stable Docling release

Select a branch in the manual `publish-nuget.yml` workflow, enable `docling_only` and enter a stable version such as `0.1.0`. The branch must contain the release commit. The workflow retains the existing CI and trusted publishing environment. It verifies and uploads just the requested Dnet.Docling package and symbols, then submits those files to NuGet.org. The shared job is skipped. No release tag is created. Reserve the version in the shared release plan because a later shared release at the same version skips the existing Docling package.

## One-time setup

1. **GitHub environment.** In the repository's **Settings → Environments**, create `nuget`. Add required reviewers if a person
   must approve each publish (Dnet.Blazor's has none).
2. **Secret.** In that environment add `NUGET_USER`: the NuGet.org **user name** of the account that owns the policy (not its
   email, not an API key). Dnet.Blazor's packages belong to the `datalnet` profile.
3. **Trusted Publishing policy.** On NuGet.org, **Trusted Publishing → Add policy**:

   | Field | Value |
   | --- | --- |
   | Provider | GitHub Actions |
   | Policy owner | The account or organization that will own the packages (the same as Dnet.Blazor's) |
   | Repository owner | `ValdtechSSO` |
   | Repository | `DnetNetWasmUI` |
   | Workflow file | `publish-nuget.yml` (file name only) |
   | Environment | `nuget` |

   The policy must allow pushing **new packages** for the first release of each ID. The repository is public, so the
   policy is active at once (private repositories start with a 7-day temporary policy).

## Publish a version

1. Set `DnetNetWasmVersion` in `Directory.Build.props`, then regenerate what quotes it and update the notes:

   ```bash
   dotnet run --project tools/Dnet.NetWasm.ApiReference -c Release
   node tools/docs-snippets.mjs
   node tools/build-llms.mjs
   ```

   Also update the version in `docs/guide/getting-started.md`, `samples/Dnet.NetWasm.Examples`, the README's status line and
   the prerelease notes (`grep -rn "<old version>"` finds them).
2. Before tagging, pack locally to see what will be published:

   ```bash
   tools/check-package.sh
   tools/check-docling-package.sh
   tools/check-pdf-packages.sh --feed artifacts/packages
   ```

3. Commit on `main`, push, wait for CI, then tag that commit and push the tag:

   ```bash
   git tag -a v0.1.0-preview.1 -m "Dnet.NetWasm 0.1.0-preview.1"
   git push origin v0.1.0-preview.1
   ```

The run waits for the `nuget` environment's approval if it has reviewers. It can also be started from **Actions → Publish NuGet
packages → Run workflow** with the version without the `v`; then select the branch or commit to publish explicitly. That run
makes no GitHub release.

## Notes

- NuGet.org never replaces a published version. `--skip-duplicate` makes a rerun safe (it pushes only what is missing), but a
  mistake in a published package needs a new version; the old one can only be unlisted.
- Rerunning a failed run replays the workflow of the tagged commit. Do not move or recreate a tag that already published.
- The `-preview.N` versions are prereleases: NuGet shows them only with "Include prerelease".
- Before the first publish, confirm which NetWasm Community License case applies to the owner's organization
  ([environment.md](migration/environment.md#licences)).
