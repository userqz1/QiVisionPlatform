add_library(qivision_d8b_native SHARED
  include/qivision_d8b_native.h
  src/qivision_d8b_native.cpp
)

target_compile_features(qivision_d8b_native PRIVATE cxx_std_20)
target_include_directories(qivision_d8b_native PUBLIC include)
target_compile_definitions(qivision_d8b_native PRIVATE WIN32_LEAN_AND_MEAN NOMINMAX UNICODE _UNICODE QV_D8B_NATIVE_EXPORTS)
target_compile_options(qivision_d8b_native PRIVATE /W4 /WX /permissive- /EHsc)
target_link_libraries(qivision_d8b_native PRIVATE d3d11 dxgi d3dcompiler d3d9 user32)

set_target_properties(qivision_d8b_native PROPERTIES
  OUTPUT_NAME "qivision_d8b_native"
  RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/bin"
  RUNTIME_OUTPUT_DIRECTORY_DEBUG "${CMAKE_BINARY_DIR}/bin"
  RUNTIME_OUTPUT_DIRECTORY_RELEASE "${CMAKE_BINARY_DIR}/bin"
  RUNTIME_OUTPUT_DIRECTORY_RELWITHDEBINFO "${CMAKE_BINARY_DIR}/bin"
)
