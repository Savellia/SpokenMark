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
./work/Icon-tests.ps1
Set-Location ..
```

To test the fixed relay locally, create an isolated npm folder. Copy **src/remote/stage/setup-lock.json** there as **package-lock.json** and write **package.json** with `{"private":true,"dependencies":{"wrangler":"4.176.0"}}`. Run `npm ci --ignore-scripts --no-audit --no-fund` inside that folder. Point NODE_PATH to its absolute node_modules directory and run `python scripts/check.py --fixed` from the checkout. The tests use Miniflare and local loopback. Keep online tunnel demos and live audio out of CI.

## Review a change

- Keep changes small. Include a regression test for behavior changes. Check idle memory, capture continuity, French and English text and manual versus automatic sharing when relevant.
- Update the French user guide and English build notes as appropriate. Do not rename protocol markers used by past profiles without a migration test.
- For dependency updates, independently check the source, license and hash, then update the lock and notices. No binaries, recordings, logs, local endpoints, keys or client configuration belong in version control.
- Run `git diff --cached --check` and `python scripts/audit.py --staged`. Inspect the full staged file list and review every image manually. The scanner is a safeguard with known limits.
- Contributions to original code are under the [MIT license](LICENSE). See [private reporting](SECURITY.md) for sensitive findings and [packaging](docs/updates.md) for release instructions.
