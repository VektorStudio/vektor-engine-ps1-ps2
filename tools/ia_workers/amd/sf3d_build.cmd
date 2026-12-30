@echo off
rem Compila as extensoes C++ do Stable Fast 3D (texture_baker, uv_unwrapper) so para o processador, com o MSVC, no
rem Python do PyTorch da AMD (tools/ia/rocm). Chamado pelo instalar_amd.sh pelo caminho curto (8.3): o caminho do
rem repositorio tem espacos e o compilador nao aceita. As opcoes vao pela variavel CL porque o PyTorch 2.9 nao as
rem injeta no build sem o ninja; o sf3d_msvc_fix.h contorna o c10.dll da roda da AMD (ver o proprio arquivo).
rem Uso: sf3d_build.cmd <pasta tools\ia em caminho curto> <pasta tools\ia_workers\amd em caminho curto>
call "C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul 2>&1 || call "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul
set USE_CUDA=0
set USE_NATIVE_ARCH=0
set DISTUTILS_USE_SDK=1
set CL=/std:c++17 /openmp /EHsc /DNOMINMAX /DTORCH_EXTENSION_NAME#_C /DTORCH_API_INCLUDE_EXTENSION_H /FI%2\sf3d_msvc_fix.h
cd /d "%1\sf3d"
"%1\rocm\Scripts\python.exe" -m pip install --no-build-isolation ./texture_baker ./uv_unwrapper
