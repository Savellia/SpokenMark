# Contributing to SpokenMark

## Build on Windows

Use x64 Windows 11 with .NET Framework 4.8, PowerShell 7, Git, CPython 3.12 x64 and Visual Studio 2022 Build Tools. Install MSBuild, Roslyn, the Desktop development with C++ workload, the Windows SDK, and CMake tools for optional acceleration. Use a short checkout path and allow several GB of temporary space. From the root of a fresh checkout in PowerShell 7 run the following.

```powershell
python scripts/build.py --tests
python scripts/check.py
```

The first command downloads hash-pinned packages from their upstream URLs, builds the desktop app and tools, and runs fixture tests. It writes the application to **build/outputs**, a file inventory to **build/inventory.json**, and test binaries to **build/work/mcp/testbin**. The second runs offline checks. The build intentionally refuses an existing output tree. Use a fresh directory for a second run.

| Goal | Command |
| --- | --- |
| Fast checks without the speech weights | `python scripts/build.py --test-only --tests --build-dir quick` then `python scripts/check.py --build-dir quick` |
| Verify the local encrypted index, exclusions and remote search | `python scripts/check.py --semantic` on a PC with compatible Windows ONNX Runtime |
| Rebuild after filling the dependency cache | `python scripts/build.py --offline --build-dir repeat --tests` |
| Build the optional OpenVINO engine on an AVX2, FMA, F16C machine | `python scripts/build.py --accelerated --build-dir fast --tests` |
| Prime optional wheels before an offline accelerated build | `python -m pip download --only-binary=:all: --no-deps --require-hashes -r scripts/accelerator.txt -d .cache` |

The default speech engine uses the upstream Windows CLI. The optional build also compiles a patched CLI and converts the encoder locally. Use a neutral build path for native distributions. C++ diagnostics can embed source paths. Reproducibility applies to pinned inputs and the build steps. Compiler, SDK, native optimization and packaging versions can change binary hashes. Do not distribute test builds.

## Test without private recordings

The automated suite creates synthetic meetings next to TEST-only executables. It never needs a real account. Run optional graphical tests from the build directory in an interactive Windows session.

```powershell
Set-Location build
Copy-Item (Get-ChildItem work/mcp/testbin/fixtures -Filter mix.wav -File -Recurse | Select-Object -First 1).FullName work/phrase.wav
./work/QA-tests.ps1
./work/Policy-tests.ps1
./work/Icon-tests.ps1
Set-Location ..
```

To test the fixed relay locally, create an isolated npm folder. Copy **src/remote/stage/setup-lock.json** there as **package-lock.json** and write **package.json** with `{"private":true,"dependencies":{"wrangler":"4.176.0"}}`. Run `npm ci --ignore-scripts --no-audit --no-fund` inside that folder. Point NODE_PATH to its absolute node_modules directory and run `python scripts/check.py --fixed` from the checkout. The tests use Miniflare and local loopback. Keep online tunnel demos and live audio out of CI.

## Review a change

- Keep changes small. Include a regression test for behavior changes. Check idle memory, capture continuity, French and English text and manual versus automatic sharing when relevant.
- Update the French user guide and English build notes as appropriate. Do not rename protocol markers used by past profiles without a migration test.
- For dependency updates, independently check the source, license and hash, then update the lock and notices. No binaries, recordings, logs, local endpoints, keys or client configuration belong in version control.
- Run `python tests/privacy_test.py`, `git diff --cached --check` and `python scripts/audit.py --staged`. Inspect the full staged file list and review every image manually. The scanner is a safeguard with known limits.
- Contributions to original code are under the [MIT license](LICENSE). See [private reporting](SECURITY.md) for sensitive findings and [packaging](docs/updates.md) for release instructions.

## Review before making sources public

Only the directory containing this guide is the repository. Never share the parent installation directory, a personal build, a profile, a Git database or the local working folder. A custom build can embed absolute paths. The verified source ZIP contains only approved files from the current commit. It has no author fields, original timestamps or Git history.

The release inventory in **scripts/public-files.txt** records a SHA-256 digest and a relative path for every approved input except itself. Text uses LF for hashing. Images use raw bytes. Preserve copyright and contact details required by upstream notices. When a file changes, inspect its complete diff, including metadata and any images. Obtain its new checksum with `python scripts/audit.py --hash README.md` using the reviewed path. Update that single inventory entry by hand, keeping the entries sorted by path. Review any new path or packaging change separately. The manifest is a review record. A contributor who edits both a file and its hash still needs independent review.

From the project directory, run the staged check before committing. For a release, use a full checkout with a clean working tree. A new export directory avoids overwriting a previous candidate.

```powershell
python scripts/audit.py --staged
python tests/privacy_test.py
python scripts/audit.py --history
python scripts/audit.py --export dist/SpokenMark-sources.zip
python scripts/audit.py --archive dist/SpokenMark-sources.zip
```

The history check examines reachable commits and identity metadata. The first, manually reviewed tree predates the manifest. New trees need their own matching inventory. Use a public or anonymous commit identity suitable for the project. Annotated tags require separate review. The workflow only runs after a Git transfer and cannot prevent a first disclosure. Review the exact files and commit metadata locally before any transfer. The commands above perform no upload.

## Checks before distribution

Run the following from the source directory with a fresh standard build. The graphical tests use a Windows desktop session and synthetic data. The signing test creates an ephemeral key and does not change Windows trust.

```powershell
python scripts/licenses.py --build-dir build
Push-Location build
try {
    ./work/Policy-tests.ps1
    python work/mcp/player-audit.py
} finally {
    Pop-Location
}
```

The default check now covers OAuth discovery, read-only filtering and the persistence acknowledgment. Use --semantic and --fixed for the separate ONNX and local relay suites. Review component-review.json manually before distributing executables.
