// Optional libjpeg-turbo helper for the two synthetic four-component JPEG fixtures.
#include <stdio.h>
#include <jpeglib.h>

int main(int argc, char **argv)
{
    struct jpeg_compress_struct j;
    struct jpeg_error_mgr errors;
    j.err = jpeg_std_error(&errors);
    jpeg_create_compress(&j);
    jpeg_stdio_dest(&j, stdout);
    j.image_width = 39;
    j.image_height = 37;
    j.input_components = 4;
    j.in_color_space = JCS_CMYK;
    jpeg_set_defaults(&j);
    if (argc > 1) jpeg_set_colorspace(&j, JCS_YCCK);
    jpeg_set_quality(&j, 87, TRUE);
    jpeg_simple_progression(&j);
    jpeg_start_compress(&j, TRUE);
    JSAMPLE row[39 * 4];
    while (j.next_scanline < 37) {
        for (int x = 0; x < 39; x++) {
            row[4*x] = 200 - x;
            row[4*x+1] = 15 + 4*x;
            row[4*x+2] = 20 + 3*j.next_scanline;
            row[4*x+3] = 155 + j.next_scanline;
        }
        JSAMPROW ptr = row;
        jpeg_write_scanlines(&j, &ptr, 1);
    }
    jpeg_finish_compress(&j);
    jpeg_destroy_compress(&j);
    return 0;
}
