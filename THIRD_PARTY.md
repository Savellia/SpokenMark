# Third-party components

The [MIT license](LICENSE) covers the original SpokenMark work. Keep upstream notices with redistributed components. The source checkout does not contain model weights, downloaded executables or third-party SDKs. [dependencies.lock.json](dependencies.lock.json) records the artifact URLs and SHA-256 digests. The build downloads and checks each selected artifact before extraction.

| Component | Purpose and terms | Notices and provenance |
| --- | --- | --- |
| [NAudio 2.2.1](https://github.com/naudio/NAudio) | Embedded Core and Wasapi assemblies, MIT | [Notice](src/License.txt) included as a resource and in the distribution |
| [whisper.cpp b5907](https://github.com/ggml-org/whisper.cpp/tree/b5907) and ggml | Local speech engine, MIT. The optional native build applies [our changes](src/spokenmark-engine.patch) | [whisper.cpp](licenses/whisper.cpp.txt), [llama.cpp](licenses/llama.cpp.txt), [SDL2](licenses/SDL2.txt) for the upstream Windows bundle |
| [OpenAI Whisper](https://github.com/openai/whisper) Large v3 Turbo | Multilingual weights in GGML format, MIT | [Model license](licenses/Whisper-model.txt) |
| [Silero VAD](https://github.com/snakers4/silero-vad) 6.2.0 | Speech activity detection, MIT | [Notice](licenses/Silero.txt) |
| [FLAC 1.5.0](https://downloads.xiph.org/releases/flac/) | Separate command-line program under GPL, Xiph BSD-style license for libFLAC | The build includes the original source tarball beside the unmodified command and DLL. Keep the COPYING files and corresponding source with the distribution. [GPL](licenses/FLAC-COPYING.GPL) and [Xiph](licenses/FLAC-COPYING.Xiph) |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime/tree/v1.17.3) | MIT C API header 1.17.3 at build time. The runtime is supplied by Windows | [Notice](src/mcp/LICENSE-onnxruntime.txt) |
| [Multilingual MiniLM L12 v2](https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2) | Semantic search, Apache-2.0. [Xenova ONNX conversion](https://huggingface.co/Xenova/paraphrase-multilingual-MiniLM-L12-v2), quantized weights and tokenizer. SpokenMark converts tokenizer.json into MCP/vocab.bin with its own vocabulary generator. This derived file differs from the upstream tokenizer | [License](src/mcp/minilm/LICENSE-MiniLM.txt) |
| [OpenVINO 2026.5.1](https://github.com/openvinotoolkit/openvino) | Optional native acceleration, Apache-2.0 and third-party terms | [OpenVINO](licenses/OpenVINO.txt), [runtime](licenses/runtime-third-party-programs.txt), [oneDNN](licenses/onednn_third-party-programs.txt), [oneTBB](licenses/onetbb_third-party-programs.txt). [Build inputs and origin of the optional runtime DLLs](scripts/accelerator.txt) |
| [Node.js 26.15.1](https://nodejs.org/dist/v26.15.1/) | Remote gateway, MIT with bundled third-party notices | [Notices](src/remote/stage/LICENSE-node.txt) |
| [cloudflared 2026.12.2](https://github.com/cloudflare/cloudflared/releases/tag/2026.12.2) | Bundled temporary tunnel executable, optional at runtime. Top-level Apache-2.0 notice. Linked dependencies need their own review | [License](src/remote/stage/LICENSE-cloudflared.txt) |
| [Wrangler 4.176.0](https://github.com/cloudflare/workers-sdk) | Optional fixed relay provisioning, downloaded on demand. Upstream MIT or Apache-2.0 terms and individual dependencies apply | [npm lock](src/remote/stage/setup-lock.json) |

Windows, the .NET Framework, the Windows SDK, Visual Studio, Python, npm and the build environment have their own terms. They are not included in this repository. A published binary distribution needs a final review of the exact bundled versions, all notices, downstream modifications and any source obligations.

## Release inventory

Run **python scripts/licenses.py --build-dir build** after a standard build. It checks inventory hashes, the FLAC source archive and COPYING files, bundled notices and optional npm lock entries. It also records Go dependencies visible in the pinned cloudflared executable. The resulting component-review.json belongs to the build directory. It is an inventory for reviewers. It cannot prove the absence of statically linked components or establish redistribution rights.

Before distributing binaries, verify the [FLAC license split](https://xiph.org/flac/license.html), any additional linked libraries and source correspondence for the actual Windows build. Review Go module notices, vocabulary provenance, converted models, [Apache attribution requirements](https://www.apache.org/licenses/LICENSE-2.0) and redistribution of the statically linked MSVC runtime. The optional OpenVINO conversion creates separate encoder XML and binary files and adds Intel and TBB libraries. It remains outside the standard release until separately reviewed. The standard package excludes the unused Parakeet DLL.
