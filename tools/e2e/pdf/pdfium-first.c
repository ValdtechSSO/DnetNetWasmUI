// Benchmark only. Link the same PDFium build used by pypdfium2. Avoid interpreter
// startup and write opaque RGBA using the same filter and deflate level as Dnet.
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <arpa/inet.h>
#include <zlib.h>

extern void FPDF_InitLibrary(void);
extern void FPDF_DestroyLibrary(void);
extern void *FPDF_LoadDocument(const char *, const char *);
extern void FPDF_CloseDocument(void *);
extern void *FPDF_LoadPage(void *, int);
extern void FPDF_ClosePage(void *);
extern float FPDF_GetPageWidthF(void *);
extern float FPDF_GetPageHeightF(void *);
extern void *FPDFBitmap_CreateEx(int, int, int, void *, int);
extern void FPDFBitmap_Destroy(void *);
extern int FPDFBitmap_FillRect(void *, int, int, int, int, unsigned long);
extern void FPDF_RenderPageBitmap(void *, void *, int, int, int, int, int, int);

static void chunk(FILE *file, const char *tag, const unsigned char *data, uint32_t length) {
    uint32_t size = htonl(length);
    uint32_t crc = crc32(0, (const Bytef *)tag, 4);
    if (length) crc = crc32(crc, data, length);
    crc = htonl(crc);
    fwrite(&size, 4, 1, file);
    fwrite(tag, 1, 4, file);
    if (length) fwrite(data, 1, length, file);
    fwrite(&crc, 4, 1, file);
}

static int render(void *page, FILE *file) {
    float w = FPDF_GetPageWidthF(page), h = FPDF_GetPageHeightF(page);
    if (!(w > 0 && w <= 16384 && h > 0 && h <= 16384)) return 1;
    int width = (int)ceilf(w), height = (int)ceilf(h);
    if (width * height > 16777216) return 1;
    int stride = width * 4;
    unsigned char *pixels = malloc((size_t)stride * height);
    if (!pixels) return 1;
    void *bitmap = FPDFBitmap_CreateEx(width, height, 4 /* BGRA */, pixels, stride);
    int status = 1;
    if (!bitmap || !FPDFBitmap_FillRect(bitmap, 0, 0, width, height, 0xffffffffUL)) goto done;
    FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, 0, 1 | 16 /* annotations, reverse byte order */);
    unsigned char header[13] = {0, 0, width >> 8, width, 0, 0, height >> 8, height, 8, 6, 0, 0, 0};
    fwrite("\x89PNG\r\n\x1a\n", 1, 8, file);
    chunk(file, "IHDR", header, sizeof header);
    z_stream z = {0};
    unsigned char filter = 0, buffer[8192];
    if (deflateInit(&z, Z_DEFAULT_COMPRESSION) != Z_OK) goto done;
    z.next_out = buffer;
    z.avail_out = sizeof buffer;
    for (int i = 0; i <= 2 * height; i++) {
        int finish = i == 2 * height;
        z.next_in = i % 2 ? pixels + (i / 2) * stride : &filter;
        z.avail_in = finish ? 0 : (i % 2 ? stride : 1);
        do {
            int code = deflate(&z, finish ? Z_FINISH : Z_NO_FLUSH);
            if (code != Z_OK && code != Z_STREAM_END) goto end_stream;
            if (!z.avail_out || code == Z_STREAM_END) {
                chunk(file, "IDAT", buffer, sizeof buffer - z.avail_out);
                z.next_out = buffer;
                z.avail_out = sizeof buffer;
            }
            if (code == Z_STREAM_END) break;
        } while (z.avail_in || finish);
    }
    chunk(file, "IEND", NULL, 0);
    status = ferror(file) != 0;
end_stream:
    deflateEnd(&z);
done:
    if (bitmap) FPDFBitmap_Destroy(bitmap);
    free(pixels);
    return status;
}

int main(int argc, char **argv) {
    if (argc != 3) return 2;
    FPDF_InitLibrary();
    void *pdf = FPDF_LoadDocument(argv[1], NULL);
    void *page = pdf ? FPDF_LoadPage(pdf, 0) : NULL;
    FILE *file = page ? fopen(argv[2], "wbx") : NULL;
    int result = file ? render(page, file) : 1;
    if (file && fclose(file)) result = 1;
    if (page) FPDF_ClosePage(page);
    if (pdf) FPDF_CloseDocument(pdf);
    FPDF_DestroyLibrary();
    return result;
}
