cmake_minimum_required(VERSION 3.21)
project(AZReflectorTest LANGUAGES CXX)
enable_testing()
find_package(Python3 REQUIRED COMPONENTS Interpreter)
if(NOT AZREFLECT_TOOL OR NOT AZREFLECT_GODOT_CPP)
    message(FATAL_ERROR "Set AZREFLECT_TOOL to the built reflector DLL and AZREFLECT_GODOT_CPP to godot-cpp.")
endif()
set(GODOTCPP_API_VERSION 4.7 CACHE STRING "")
add_subdirectory("${AZREFLECT_GODOT_CPP}" godot-cpp)
include(../cmake/AZGodotHeaderTool.cmake)

foreach(module IN ITEMS combat network)
    add_library(${module} MODULE "${module}.cpp")
    target_include_directories(${module} PRIVATE ../include)
    target_compile_features(${module} PRIVATE cxx_std_17)
endforeach()

add_library(reflection_fixture SHARED fixture.cpp)
target_link_libraries(reflection_fixture PRIVATE godot::cpp)
target_compile_features(reflection_fixture PRIVATE cxx_std_17)
azreflect_generate(reflection_fixture
    HEADER weapon.hpp
    PLUGINS combat network
    DEFINITIONS "AZ_TEST_DEBUG=$<CONFIG:Debug>"
)

add_test(
    NAME reflected_descriptors
    COMMAND "${Python3_EXECUTABLE}"
        "${CMAKE_CURRENT_SOURCE_DIR}/verify.py"
        "${CMAKE_CURRENT_BINARY_DIR}/azreflect/$<CONFIG>/reflection_fixture_register_reflection/reflection.json"
        "$<CONFIG>"
        "${CMAKE_CXX_COMPILER_ID}"
)
