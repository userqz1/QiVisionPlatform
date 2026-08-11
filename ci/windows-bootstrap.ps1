$ErrorActionPreference = 'Stop'

# Some automation hosts inject both Path and PATH. MSBuild treats them as
# duplicate dictionary keys when spawning CL.exe, so normalize the process
# environment without changing the machine or user environment.
$processPath = $env:Path
[Environment]::SetEnvironmentVariable('PATH', $null, 'Process')
[Environment]::SetEnvironmentVariable('Path', $null, 'Process')
[Environment]::SetEnvironmentVariable('Path', $processPath, 'Process')

cmake --preset windows-x64-debug
if ($LASTEXITCODE -ne 0) { throw "CMake configure failed with exit code $LASTEXITCODE" }

cmake --build --preset windows-x64-debug
if ($LASTEXITCODE -ne 0) { throw "CMake build failed with exit code $LASTEXITCODE" }

ctest --preset windows-x64-debug
if ($LASTEXITCODE -ne 0) { throw "CTest failed with exit code $LASTEXITCODE" }

dotnet build QiVisionPlatform.sln --configuration Debug
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }
