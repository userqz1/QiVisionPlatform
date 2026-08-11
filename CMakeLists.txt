cmake_minimum_required(VERSION 3.28)

project(QiVisionPlatform VERSION 0.0.0 LANGUAGES CXX)

include(CTest)
include(cmake/QiVisionEmptyArea.cmake)

add_subdirectory(runtime-cpp)
add_subdirectory(viewer-native)
add_subdirectory(data-services-cpp)
add_subdirectory(plugins)
add_subdirectory(sdk)
add_subdirectory(tools)

if(BUILD_TESTING)
  add_test(
    NAME qivision.bootstrap.repository-layout
    COMMAND "${CMAKE_COMMAND}" -DQIVISION_REPOSITORY_ROOT=${CMAKE_SOURCE_DIR}
            -P "${CMAKE_SOURCE_DIR}/cmake/VerifyBootstrap.cmake"
  )
endif()
