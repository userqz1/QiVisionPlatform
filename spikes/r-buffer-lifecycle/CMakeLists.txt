# SPDX-License-Identifier: CC0-1.0
#
# STANDALONE spike build. Deliberately NOT referenced by the repository root
# CMakeLists.txt: this must not become part of the product build, and the root build
# files are outside this Work Item's write set.
#
# Configure and build from this directory:
#   cmake -S . -B build
#   cmake --build build --config Release
#   ctest --test-dir build -C Release --output-on-failure

cmake_minimum_required(VERSION 3.28)
project(spike_r_buffer_lifecycle LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# Sources are UTF-8. Without /utf-8 MSVC reads them in the system ANSI codepage, which
# on a zh-CN host is 936 and produces C4819 on every file containing a non-ASCII
# character. Telling the compiler the actual encoding is the fix; stripping the
# characters would only hide it until someone adds one back.
# /EHsc is set explicitly rather than relied upon. CMake happens to put it in the
# default CMAKE_CXX_FLAGS on some hosts, so a build that inherits it silently is not
# evidence that the target is configured correctly: the test harness throws, and on a
# host without that default MSVC emits C4530. Stating it makes the guarantee a property
# of this file instead of a property of the machine. (RV finding 4)
if(MSVC)
    set(SPIKE_WARNINGS /W4 /permissive- /utf-8 /EHsc)
else()
    set(SPIKE_WARNINGS -Wall -Wextra -Wpedantic)
endif()

add_library(spike_buffer_pool STATIC
    src/buffer_pool.cpp
)
target_include_directories(spike_buffer_pool PUBLIC include)
target_compile_options(spike_buffer_pool PRIVATE ${SPIKE_WARNINGS})

add_executable(spike_buffer_pool_tests
    tests/main.cpp
    tests/test_stale_reference.cpp
    tests/test_active_lease.cpp
    tests/test_suspect_quarantine.cpp
    tests/test_confirmed_reclaim.cpp
    tests/test_capacity_circuit.cpp
    tests/test_generation_exhaustion.cpp
    tests/test_concurrency.cpp
)
target_link_libraries(spike_buffer_pool_tests PRIVATE spike_buffer_pool)
target_include_directories(spike_buffer_pool_tests PRIVATE tests)

find_package(Threads REQUIRED)
target_link_libraries(spike_buffer_pool_tests PRIVATE Threads::Threads)

target_compile_options(spike_buffer_pool_tests PRIVATE ${SPIKE_WARNINGS})

enable_testing()
add_test(NAME spike_buffer_pool_tests COMMAND spike_buffer_pool_tests)
