cmake_minimum_required(VERSION 3.28)
project(QiVisionD8BViewerSpike LANGUAGES CXX)

if(NOT WIN32)
  message(FATAL_ERROR "The D8-B WPF host spike is Windows-only. It does not constrain the cross-platform Viewer3D.Core design.")
endif()

add_subdirectory(native)
