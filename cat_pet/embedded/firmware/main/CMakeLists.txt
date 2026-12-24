if(NOT EXISTS "${CMAKE_CURRENT_LIST_DIR}/pair/server.pem")
    message(FATAL_ERROR "Run bash ../scripts/pair.sh before the first build")
endif()
idf_component_register(SRCS "main.c" "link.c" "stream_state.c" "packet.c" "display_mode.c" "prism_render.c" "discovery.c"
    INCLUDE_DIRS "."
    EMBED_TXTFILES "pair/server.pem" "pair/server.key"
    EMBED_FILES "pair/token.bin"
    PRIV_REQUIRES pet_render pet_display pet_wifi esp_driver_jpeg esp_driver_ppa esp_timer
                  esp_driver_gpio nvs_flash esp-tls lwip mbedtls esp_hw_support)
