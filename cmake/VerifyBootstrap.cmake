if(NOT DEFINED QIVISION_REPOSITORY_ROOT)
  message(FATAL_ERROR "QIVISION_REPOSITORY_ROOT is required")
endif()

set(required_paths
  AGENTS.md
  CMakeLists.txt
  CMakePresets.json
  Directory.Build.props
  QiVisionPlatform.sln
  contracts/data
  contracts/platform-protocol
  contracts/workflow
  contracts/project-schema
  contracts/plugin
  runtime-cpp/base
  runtime-cpp/buffer
  runtime-cpp/workflow-engine
  runtime-cpp/protocol-server
  runtime-cpp/preview-service
  runtime-cpp/plugin-host
  runtime-cpp/adapters
  runtime-cpp/host
  studio-dotnet/platform-client
  studio-dotnet/domain
  studio-dotnet/shell
  studio-dotnet/workflow-editor
  studio-dotnet/property-editor
  studio-dotnet/viewer2d
  studio-dotnet/viewer3d-host
  viewer-native/core
  viewer-native/transport
  viewer-native/backends
  data-services-cpp/artifact-store
  data-services-cpp/run-store
  data-services-cpp/recording
  data-services-cpp/catalog
  data-services-cpp/retention
  operator/gateway
  operator/web
  tests/contract
  tests/conformance
  tests/integration
  tests/compatibility
  tests/fault-injection
  tests/performance
)

foreach(relative_path IN LISTS required_paths)
  if(NOT EXISTS "${QIVISION_REPOSITORY_ROOT}/${relative_path}")
    message(FATAL_ERROR "Missing P-002 path: ${relative_path}")
  endif()
endforeach()

message(STATUS "QiVision P-002 repository layout verified")
