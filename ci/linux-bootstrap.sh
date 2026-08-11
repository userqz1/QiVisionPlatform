#!/usr/bin/env bash
set -euo pipefail

cmake --preset linux-x64-debug
cmake --build --preset linux-x64-debug
ctest --preset linux-x64-debug
dotnet build studio-dotnet/platform-client/QiVision.Platform.Client.csproj --configuration Debug
