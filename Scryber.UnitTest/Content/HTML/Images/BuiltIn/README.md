# Built-in reader test images

Small PNGs and JPEGs for `Imaging/ImageBuiltIn_Tests.cs`, covering the PNG colour types, bit depths and transparency
the engine reads without an image decoder, the PNGs it leaves to the decoder (16-bit, interlaced), and JPEG colour
spaces, resolution headers and EXIF.

- `make-pngs.py <folder>` writes the PNGs (rows cycle through all five PNG filters).
- `make-jpegs.swift <folder>` writes the base JPEGs with macOS ImageIO; `make-jpeg-variants.py`, run in that folder,
  derives exif-first, bare, jfif-dpcm and progressive-aspect from them.
