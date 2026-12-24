cmake_minimum_required(VERSION 3.22)
set(IDF_TARGET esp32p4)
set(SDKCONFIG_DEFAULTS "sdkconfig.defaults;components/pet_wifi/sdkconfig.wifi.defaults")
include($ENV{IDF_PATH}/tools/cmake/project.cmake)
project(PrismPaws_Firmware)

# ESP32-P4 v3.2, IDF 6.1: CPU1's tight poll can stall CPU0 while it fills the
# first FreeRTOS stack (ROM memset, MCAUSE=7). Space reads by 10 us before
# scheduler start. Keep the system SDK, both cores and watchdogs unchanged.
# See https://github.com/espressif/esp-idf/issues/19369
if(IDF_TARGET STREQUAL "esp32p4" AND NOT CONFIG_FREERTOS_UNICORE
   AND IDF_VERSION_MAJOR EQUAL 6 AND IDF_VERSION_MINOR EQUAL 1)
    idf_component_get_property(rtos freertos COMPONENT_LIB)
    idf_component_get_property(rtos_dir freertos COMPONENT_DIR)
    set(startup "${rtos_dir}/app_startup.c")
    set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${startup}")
    file(READ "${startup}" original)
    string(REPLACE "while (port_xSchedulerRunning[0] == 0) {\n        ;"
                   "while (port_xSchedulerRunning[0] == 0) {\n        esp_rom_delay_us(10);"
                   paced "${original}")
    if(NOT paced STREQUAL original)
        set(local_startup "${CMAKE_BINARY_DIR}/pet_app_startup.c")
        file(CONFIGURE OUTPUT "${local_startup}"
             CONTENT "#include \"esp_rom_sys.h\"\n${paced}" @ONLY)
        get_target_property(rtos_srcs ${rtos} SOURCES)
        list(FILTER rtos_srcs EXCLUDE REGEX "(^|/)app_startup[.]c$")
        set_property(TARGET ${rtos} PROPERTY SOURCES "${rtos_srcs};${local_startup}")
        message(STATUS "P4 CPU1 scheduler wait backoff enabled")
    endif()
endif()
