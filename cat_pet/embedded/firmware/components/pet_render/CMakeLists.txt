# A stale five-cat atlas places the keyboard and mouse beyond the blob.
# Validate six 520x440 cats plus the two device sprites before linking it.
set(pet_atlas_path "${CMAKE_CURRENT_LIST_DIR}/pet_atlas.bin")
if(EXISTS "${pet_atlas_path}")
    file(SIZE "${pet_atlas_path}" pet_atlas_bytes)
endif()
math(EXPR pet_atlas_expected "2 * (6 * 520 * 440 + 660 * 172 + 88 * 68)")
if(NOT pet_atlas_bytes EQUAL pet_atlas_expected)
    message(FATAL_ERROR "Missing or stale pet_atlas.bin. Run node embedded/art/atlas.mjs before building P4.")
endif()
idf_component_register(SRCS "pet_render.c" INCLUDE_DIRS "include"
                       EMBED_FILES "pet_atlas.bin")
