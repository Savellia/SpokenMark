$ErrorActionPreference='Stop'
$vs=& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$cm=Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
if(!(Test-Path $cm)){throw "Install CMake tools for Visual Studio"}
& $cm -S work/src/whisper.cpp-b5907 -B work/fastbuild -G 'Visual Studio 17 2022' -A x64 -DWHISPER_OPENVINO=ON "-DOpenVINO_DIR=$pwd\work\accel\openvino\cmake" -DWHISPER_BUILD_TESTS=OFF -DWHISPER_BUILD_SERVER=OFF -DGGML_NATIVE=OFF -DGGML_AVX2=ON -DGGML_FMA=ON -DGGML_F16C=ON -DBUILD_SHARED_LIBS=OFF -DGGML_OPENMP=OFF -DCMAKE_CXX_STANDARD=17 *> work/config.log
if($LASTEXITCODE){Get-Content work/config.log -Tail 30;exit 1}
& $cm --build work/fastbuild --target whisper-cli --config Release --parallel 2 *> work/build.log
if($LASTEXITCODE){Get-Content work/build.log -Tail 40; throw "Native build failed"}
Get-Content work/build.log -Tail 6
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Force outputs/Whisper/Fast|Out-Null
Copy-Item work/fastbuild/bin/Release/whisper-cli.exe outputs/Whisper/Fast/spokenmark-engine.exe
foreach($file in 'openvino','openvino_intel_cpu_plugin','openvino_intel_gpu_plugin','openvino_ir_frontend','tbb12','tbbbind_2_5','tbbmalloc'){Copy-Item "work/accel/openvino/libs/$file.dll" outputs/Whisper/Fast}
Copy-Item work/src/whisper.cpp-b5907/LICENSE outputs/Whisper/Fast/LICENSE-whisper.txt
