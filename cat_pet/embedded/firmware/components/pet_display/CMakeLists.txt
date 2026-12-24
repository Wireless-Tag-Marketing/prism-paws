idf_component_register(
    SRCS "pet_display.c"
    INCLUDE_DIRS "include"
    PRIV_REQUIRES esp_lcd esp_driver_gpio esp_hw_support
)
