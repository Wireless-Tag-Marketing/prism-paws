// WT9932P4C61-TINY board wiring and timings follow Wireless-Tag WT_BSP
// components/wt_bsp/boards/WT9932P4C61-TINY/board.c and features/dsi.
// The panel register table and its provenance are in st7102_commands.h.
#include "pet_display.h"

#include <stdbool.h>

#include "sdkconfig.h"
#include "driver/gpio.h"
#include "esp_attr.h"
#include "esp_check.h"
#include "esp_lcd_mipi_dsi.h"
#include "esp_lcd_panel_io.h"
#include "esp_lcd_panel_ops.h"
#include "esp_ldo_regulator.h"
#include "esp_log.h"
#include "freertos/FreeRTOS.h"
#include "freertos/semphr.h"
#include "freertos/task.h"

#include "st7102_commands.h"

#if !defined(CONFIG_IDF_TARGET_ESP32P4) || CONFIG_ESP32P4_REV_MIN_FULL < 300
#error "The WT9932P4C61-TINY display requires ESP32-P4 revision 3.x for RGB565 to RGB888 conversion."
#endif

#define ST7102_CMD_BRIGHTNESS_CTRL    0x53
#define ST7102_CMD_BRIGHTNESS_SET     0x51
#define ST7102_BRIGHTNESS_CTRL_ENABLE 0x2C
#define ST7102_BRIGHTNESS_MAX         0xFF

static const gpio_num_t LCD_RESET = GPIO_NUM_27;
static const gpio_num_t LCD_BACKLIGHT_EN = GPIO_NUM_26;
enum { FB_COUNT = 3 };

static const char *TAG = "pet_display";
static esp_ldo_channel_handle_t phy_supply;
static esp_lcd_dsi_bus_handle_t bus;
static esp_lcd_panel_io_handle_t dbi;
static esp_lcd_panel_handle_t panel;
static void *buffers[FB_COUNT];
static unsigned next_buffer;
static bool pending;
static DRAM_ATTR StaticSemaphore_t frame_done_storage;
static SemaphoreHandle_t frame_done;

static bool IRAM_ATTR on_frame_done(esp_lcd_panel_handle_t lcd,
                                    esp_lcd_dpi_panel_event_data_t *event,
                                    void *context)
{
    BaseType_t woken = pdFALSE;
    xSemaphoreGiveFromISR((SemaphoreHandle_t)context, &woken);
    return woken == pdTRUE;
}

static esp_err_t st7102_backlight_on(uint8_t brightness)
{
    const uint8_t ctrl = ST7102_BRIGHTNESS_CTRL_ENABLE;
    ESP_RETURN_ON_ERROR(esp_lcd_panel_io_tx_param(dbi, ST7102_CMD_BRIGHTNESS_CTRL, &ctrl, 1),
                        TAG, "ST7102 enable backlight (0x53)");
    ESP_RETURN_ON_ERROR(esp_lcd_panel_io_tx_param(dbi, ST7102_CMD_BRIGHTNESS_SET, &brightness, 1),
                        TAG, "ST7102 set brightness (0x51)");
    ESP_LOGI(TAG, "ST7102 backlight DCS 0x53=0x%02X, 0x51=0x%02X", ctrl, brightness);
    return ESP_OK;
}

static esp_err_t configure_controller(void)
{
    const gpio_config_t rst = {
        .pin_bit_mask = 1ULL << LCD_RESET,
        .mode = GPIO_MODE_OUTPUT,
    };
    ESP_RETURN_ON_ERROR(gpio_config(&rst), TAG, "reset pin");
    ESP_RETURN_ON_ERROR(gpio_set_level(LCD_RESET, 0), TAG, "assert reset");
    vTaskDelay(pdMS_TO_TICKS(10));
    ESP_RETURN_ON_ERROR(gpio_set_level(LCD_RESET, 1), TAG, "release reset");
    vTaskDelay(pdMS_TO_TICKS(120));

    for (size_t i = 0; i < sizeof(st7102_commands) / sizeof(st7102_commands[0]); ++i) {
        const st7102_command_t *c = &st7102_commands[i];
        ESP_RETURN_ON_ERROR(esp_lcd_panel_io_tx_param(dbi, c->cmd, c->data, c->count),
                            TAG, "ST7102 command 0x%02X", c->cmd);
        if (c->delay_ms) {
            vTaskDelay(pdMS_TO_TICKS(c->delay_ms));
        }
    }
    return ESP_OK;
}

esp_err_t pet_display_init(void)
{
    ESP_RETURN_ON_FALSE(!panel, ESP_ERR_INVALID_STATE, TAG, "display already initialized");
    const esp_ldo_channel_config_t ldo = {.chan_id = 3, .voltage_mv = 2500};
    const esp_lcd_dsi_bus_config_t dsi_config = {
        .bus_id = 0,
        .num_data_lanes = 2,
        .lane_bit_rate_mbps = 1000,
    };
    const esp_lcd_dbi_io_config_t io_config = {
        .virtual_channel = 0,
        .lcd_cmd_bits = 8,
        .lcd_param_bits = 8,
    };
    const esp_lcd_dpi_panel_config_t dpi_config = {
        .virtual_channel = 0,
        .dpi_clk_src = MIPI_DSI_DPI_CLK_SRC_DEFAULT,
        .dpi_clock_freq_mhz = 24,
        // P4 v3 has separate DSI bridge input and output formats. Keep the
        // panel's original 24-bit bus mode while storing 16-bit PSRAM frames.
        .in_color_format = LCD_COLOR_FMT_RGB565,
        .out_color_format = LCD_COLOR_FMT_RGB888,
        .num_fbs = FB_COUNT,
        .video_timing = {
            .h_size = PET_DISPLAY_WIDTH,
            .v_size = PET_DISPLAY_HEIGHT,
            .hsync_back_porch = 40,
            .hsync_pulse_width = 2,
            .hsync_front_porch = 40,
            .vsync_back_porch = 10,
            .vsync_pulse_width = 2,
            .vsync_front_porch = 145,
        },
    };
    const esp_lcd_dpi_panel_event_callbacks_t callbacks = {
        .on_frame_buf_complete = on_frame_done,
    };
    esp_err_t ret;
    // Keep the board's backlight gate off until scanout starts. The revised
    // ST7102 controls brightness via DCS, so GPIO26 must not dim it with PWM.
    const gpio_config_t gate = {
        .pin_bit_mask = 1ULL << LCD_BACKLIGHT_EN,
        .mode = GPIO_MODE_OUTPUT,
    };
    ESP_RETURN_ON_ERROR(gpio_config(&gate), TAG, "backlight gate");
    ESP_GOTO_ON_ERROR(gpio_set_level(LCD_BACKLIGHT_EN, 0), fail, TAG, "backlight off");
    ESP_GOTO_ON_ERROR(esp_ldo_acquire_channel(&ldo, &phy_supply), fail, TAG, "DSI LDO");
    ESP_GOTO_ON_ERROR(esp_lcd_new_dsi_bus(&dsi_config, &bus), fail, TAG, "DSI bus");
    ESP_GOTO_ON_ERROR(esp_lcd_new_panel_io_dbi(bus, &io_config, &dbi), fail, TAG, "DBI IO");
    ESP_GOTO_ON_ERROR(esp_lcd_new_panel_dpi(bus, &dpi_config, &panel), fail, TAG, "DPI panel");
    ESP_GOTO_ON_ERROR(esp_lcd_dpi_panel_get_frame_buffer(panel, FB_COUNT, &buffers[0],
                                                        &buffers[1], &buffers[2]),
                      fail, TAG, "DPI frame buffers");
    for (unsigned i = 0; i < FB_COUNT; ++i) {
        ESP_GOTO_ON_FALSE(((uintptr_t)buffers[i] % CONFIG_CACHE_L2_CACHE_LINE_SIZE) == 0,
                          ESP_ERR_INVALID_STATE, fail, TAG, "DPI DMA alignment");
    }
    frame_done = xSemaphoreCreateBinaryStatic(&frame_done_storage);
    ESP_GOTO_ON_FALSE(frame_done, ESP_ERR_NO_MEM, fail, TAG, "frame semaphore");
    ESP_GOTO_ON_ERROR(esp_lcd_dpi_panel_register_event_callbacks(panel, &callbacks, frame_done),
                      fail, TAG, "DPI callback");
    ESP_GOTO_ON_ERROR(configure_controller(), fail, TAG, "ST7102 init");
    // The vendor sequence has completed Sleep Out and Display On, including delays.
    ESP_GOTO_ON_ERROR(st7102_backlight_on(ST7102_BRIGHTNESS_MAX), fail, TAG, "ST7102 backlight");
    ESP_GOTO_ON_ERROR(esp_lcd_panel_init(panel), fail, TAG, "start scanout");
    next_buffer = 1; // IDF starts the DMA engine on buffer 0.
    pending = false;
    ESP_GOTO_ON_ERROR(gpio_set_level(LCD_BACKLIGHT_EN, 1), fail, TAG, "backlight on");
    ESP_LOGI(TAG, "ST7102 %dx%d, RGB565 framebuffer, two DSI lanes", PET_DISPLAY_WIDTH,
             PET_DISPLAY_HEIGHT);
    return ESP_OK;

fail:
    if (panel) {
        esp_lcd_panel_del(panel);
        panel = NULL;
    }
    if (frame_done) {
        vSemaphoreDelete(frame_done);
        frame_done = NULL;
    }
    if (dbi) {
        esp_lcd_panel_io_del(dbi);
        dbi = NULL;
    }
    if (bus) {
        esp_lcd_del_dsi_bus(bus);
        bus = NULL;
    }
    if (phy_supply) {
        esp_ldo_release_channel(phy_supply);
        phy_supply = NULL;
    }
    gpio_set_level(LCD_BACKLIGHT_EN, 0);
    gpio_reset_pin(LCD_RESET);
    return ret;
}

uint16_t *pet_display_back_buffer(void)
{
    // At most one frame queued. With three buffers, the next target is
    // distinct from both the one being scanned and the just-submitted one.
    return panel ? buffers[next_buffer] : NULL;
}

esp_err_t pet_display_present(const uint16_t *pixels)
{
    if (!panel) return ESP_ERR_INVALID_STATE;
    if (pixels != buffers[next_buffer]) return ESP_ERR_INVALID_ARG;
    if (pending && xSemaphoreTake(frame_done, pdMS_TO_TICKS(100)) != pdTRUE) {
        return ESP_ERR_TIMEOUT;
    }
    pending = false;
    // IDF writes back the CPU overlay and flips the DMA buffer index.
    ESP_RETURN_ON_ERROR(esp_lcd_panel_draw_bitmap(panel, 0, 0, PET_DISPLAY_WIDTH,
                                                 PET_DISPLAY_HEIGHT, pixels),
                        TAG, "swap framebuffer");
    xSemaphoreTake(frame_done, 0); // Discard any event from the previous refresh.
    next_buffer = (next_buffer + 1) % FB_COUNT;
    pending = true;
    return ESP_OK;
}
